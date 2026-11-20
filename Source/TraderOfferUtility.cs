using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace Arakos.CallATrader
{
    /// <summary>
    /// Validation outcome when checking whether a colony map can currently receive an orbital trader offer.
    /// </summary>
    internal enum OfferValidationStatus
    {
        /// <summary>
        /// All conditions are met and an orbital trader offer can proceed.
        /// </summary>
        Valid = 0,

        /// <summary>
        /// No orbital trader definitions are available or the target map has no passing-ship manager.
        /// </summary>
        NoOrbitalTradersAvailable = 1,

        /// <summary>
        /// The map already has the maximum supported number of passing orbital ships.
        /// </summary>
        TooManyTraders = 2
    }

    /// <summary>
    /// Stateless domain utility methods for orbital trader offers, fee calculation,
    /// launchable silver counting, and cooldown clamping.
    /// </summary>
    /// <remarks>
    /// All methods are stateless and thread-safe, avoiding LINQ allocations in hot paths.
    /// </remarks>
    internal static class TraderOfferUtility
    {
        /// <summary>
        /// Calculates the silver fee for a trader offer from a settings snapshot and rolled values.
        /// </summary>
        /// <param name="settings">Atomic snapshot of mod settings.</param>
        /// <param name="colonyWealth">Total wealth of the target colony map.</param>
        /// <param name="relativeRateRoll">Randomly rolled percentage within <see cref="CallATraderSettingsSnapshot.RelativeCostRange"/>.</param>
        /// <param name="absoluteRoll">Randomly rolled silver amount within <see cref="CallATraderSettingsSnapshot.AbsoluteCostRange"/>.</param>
        /// <returns>A non-negative silver fee; absolute fees are rounded down to multiples of 10.</returns>
        public static int CalculateFee(
            in CallATraderSettingsSnapshot settings,
            float colonyWealth,
            float relativeRateRoll,
            int absoluteRoll)
        {
            if (settings.ConsiderColonyWealth)
            {
                float safeWealth = colonyWealth > 0f && float.IsFinite(colonyWealth) ? colonyWealth : 0f;
                float safeRate = relativeRateRoll > 0f && float.IsFinite(relativeRateRoll) ? relativeRateRoll : 0f;
                double rawFee = safeWealth * (double)safeRate / 100.0;
                if (rawFee >= int.MaxValue)
                {
                    return int.MaxValue;
                }
                return Math.Max(0, (int)rawFee);
            }

            int clampedAbsolute = Math.Max(0, absoluteRoll);
            return (clampedAbsolute / 10) * 10;
        }

        /// <summary>
        /// Counts all silver currently launchable for trade on the specified map.
        /// </summary>
        /// <param name="map">Target colony map to inspect.</param>
        /// <returns>Total stack count of launchable silver, or <c>0</c> if <paramref name="map"/> is <c>null</c>.</returns>
        public static int CountLaunchableSilver(Map map)
        {
            if (map == null)
            {
                return 0;
            }

            return CountLaunchableSilver(TradeUtility.AllLaunchableThingsForTrade(map), ThingDefOf.Silver);
        }

        /// <summary>
        /// Counts the total stack count of items matching <paramref name="silverDef"/> in a single O(M) pass with O(1) space.
        /// </summary>
        /// <param name="launchableThings">Sequence of launchable things near orbital trade beacons.</param>
        /// <param name="silverDef">Thing definition representing silver.</param>
        /// <returns>Total stack count of matching silver items, saturating at <see cref="int.MaxValue"/> on overflow.</returns>
        public static int CountLaunchableSilver(IEnumerable<Thing> launchableThings, ThingDef silverDef)
        {
            if (launchableThings == null || silverDef == null)
            {
                return 0;
            }

            long total = 0;
            foreach (Thing thing in launchableThings)
            {
                if (thing != null && ReferenceEquals(thing.def, silverDef) && thing.stackCount > 0)
                {
                    total += thing.stackCount;
                }
            }

            return total >= int.MaxValue ? int.MaxValue : (int)total;
        }

        /// <summary>
        /// Collects all orbital <see cref="TraderKindDef"/> entries from <paramref name="allDefs"/> in a single O(D) pass.
        /// </summary>
        /// <param name="allDefs">Complete list of loaded trader kind definitions.</param>
        /// <returns>A list containing only non-null orbital trader definitions.</returns>
        public static List<TraderKindDef> GetOrbitalTraderDefs(IReadOnlyList<TraderKindDef> allDefs)
        {
            List<TraderKindDef> orbitalDefs = new List<TraderKindDef>();
            if (allDefs == null)
            {
                return orbitalDefs;
            }

            for (int i = 0; i < allDefs.Count; i++)
            {
                TraderKindDef def = allDefs[i];
                if (def != null && def.orbital)
                {
                    orbitalDefs.Add(def);
                }
            }

            return orbitalDefs;
        }

        /// <summary>
        /// Determines whether <paramref name="traderDefs"/> contains at least one orbital trader definition.
        /// </summary>
        /// <param name="traderDefs">Collection of trader definitions to scan.</param>
        /// <returns><c>true</c> if at least one non-null orbital trader exists; otherwise <c>false</c>.</returns>
        public static bool HasOrbitalTrader(IList<TraderKindDef> traderDefs)
        {
            if (traderDefs == null)
            {
                return false;
            }

            for (int i = 0; i < traderDefs.Count; i++)
            {
                TraderKindDef def = traderDefs[i];
                if (def != null && def.orbital)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Validates whether the target map and trader definitions permit an orbital trader visiting offer.
        /// </summary>
        /// <param name="map">Target colony map.</param>
        /// <param name="traderDefs">Available trader definitions.</param>
        /// <param name="maxPassingShips">Maximum simultaneous passing ships allowed by the base game.</param>
        /// <returns>An <see cref="OfferValidationStatus"/> describing whether the offer is allowed or why it was refused.</returns>
        public static OfferValidationStatus ValidateOfferConditions(
            Map map,
            IList<TraderKindDef> traderDefs,
            int maxPassingShips)
        {
            if (map == null || map.passingShipManager == null || !HasOrbitalTrader(traderDefs))
            {
                return OfferValidationStatus.NoOrbitalTradersAvailable;
            }

            List<PassingShip> passingShips = map.passingShipManager.passingShips;
            if (passingShips != null && passingShips.Count >= maxPassingShips)
            {
                return OfferValidationStatus.TooManyTraders;
            }

            return OfferValidationStatus.Valid;
        }

        /// <summary>
        /// Clamps a cooldown expiration tick so it never exceeds <paramref name="currentTicksAbs"/> plus
        /// <paramref name="maxCooldownDays"/> days, protecting against 32-bit integer overflow.
        /// </summary>
        /// <param name="disabledUntilTick">Stored absolute tick until which calling is disabled.</param>
        /// <param name="currentTicksAbs">Current absolute game tick.</param>
        /// <param name="maxCooldownDays">Configured upper bound on cooldown length in days.</param>
        /// <returns>The clamped absolute tick.</returns>
        public static int ClampCooldownTick(int disabledUntilTick, int currentTicksAbs, int maxCooldownDays)
        {
            long safeMaxDays = Math.Max(0, maxCooldownDays);
            long maxAllowed = (long)currentTicksAbs + (safeMaxDays * GenDate.TicksPerDay);
            int clampedMax = maxAllowed >= int.MaxValue ? int.MaxValue : (int)maxAllowed;
            return disabledUntilTick >= clampedMax ? clampedMax : disabledUntilTick;
        }
    }
}
