using System.Threading;
using UnityEngine;
using Verse;

namespace Arakos.CallATrader
{
    /// <summary>
    /// Immutable point-in-time snapshot of <see cref="CallATraderSettings"/> for consistent,
    /// thread-safe reads across concurrent callers without torn multi-field reads.
    /// </summary>
    public readonly struct CallATraderSettingsSnapshot
    {
        /// <summary>
        /// Gets the configured absolute silver cost range.
        /// </summary>
        public IntRange AbsoluteCostRange { get; }

        /// <summary>
        /// Gets the configured relative colony-wealth percentage cost range.
        /// </summary>
        public FloatRange RelativeCostRange { get; }

        /// <summary>
        /// Gets the configured arrival delay range in days.
        /// </summary>
        public IntRange DelayRange { get; }

        /// <summary>
        /// Gets the configured request cooldown range in days.
        /// </summary>
        public IntRange CooldownRange { get; }

        /// <summary>
        /// Gets the configured offer expiration timeout range in hours.
        /// </summary>
        public IntRange TimeoutRange { get; }

        /// <summary>
        /// Gets a value indicating whether offer letters expire after a timeout.
        /// </summary>
        public bool TimeoutActive { get; }

        /// <summary>
        /// Gets a value indicating whether players may freely select the orbital trader type.
        /// </summary>
        public bool CanSelectTraderType { get; }

        /// <summary>
        /// Gets a value indicating whether the visiting offer incident may fire randomly.
        /// </summary>
        public bool RandomEventAllowed { get; }

        /// <summary>
        /// Gets a value indicating whether trader fees scale with colony wealth.
        /// </summary>
        public bool ConsiderColonyWealth { get; }

        /// <summary>
        /// Initializes a new <see cref="CallATraderSettingsSnapshot"/> instance.
        /// </summary>
        public CallATraderSettingsSnapshot(
            IntRange absoluteCostRange,
            FloatRange relativeCostRange,
            IntRange delayRange,
            IntRange cooldownRange,
            IntRange timeoutRange,
            bool timeoutActive,
            bool canSelectTraderType,
            bool randomEventAllowed,
            bool considerColonyWealth)
        {
            AbsoluteCostRange = absoluteCostRange;
            RelativeCostRange = relativeCostRange;
            DelayRange = delayRange;
            CooldownRange = cooldownRange;
            TimeoutRange = timeoutRange;
            TimeoutActive = timeoutActive;
            CanSelectTraderType = canSelectTraderType;
            RandomEventAllowed = randomEventAllowed;
            ConsiderColonyWealth = considerColonyWealth;
        }
    }

    /// <summary>
    /// Persistent user configuration for the Call A Trader mod.
    /// </summary>
    /// <remarks>
    /// All serialized reads, UI mutations, and snapshot reads are synchronized via an internal lock.
    /// Prefer <see cref="GetSnapshot"/> in gameplay and background logic to obtain an atomic view of all fields.
    /// </remarks>
    public class CallATraderSettings : ModSettings
    {
        // Delay for tradeship arrival is configurable between 0 and 15 days (one quadrum).
        private static readonly IntRange BoundsDelayRange = new IntRange(0, 15);
        // Cooldown between call requests is configurable between 0 and 60 days (one year).
        private static readonly IntRange BoundsCooldownRange = new IntRange(0, 60);
        // Offer expiration timeout is configurable between 1 and 72 hours.
        private static readonly IntRange BoundsTimeoutRange = new IntRange(1, 72);

        private readonly Lock syncLock = new Lock();

        /// <summary>
        /// Absolute silver fee range used when <see cref="considerColonyWealth"/> is <c>false</c>.
        /// </summary>
        public IntRange absolutCostRange = new IntRange(400, 800);

        /// <summary>
        /// Relative percentage-of-wealth fee range used when <see cref="considerColonyWealth"/> is <c>true</c>.
        /// </summary>
        public FloatRange relativeCostRange = new FloatRange(0.5f, 2f);

        /// <summary>
        /// Arrival delay range in days.
        /// </summary>
        public IntRange delayRange = new IntRange(2, 5);

        /// <summary>
        /// Request cooldown range in days.
        /// </summary>
        public IntRange cooldownRange = new IntRange(10, 30);

        /// <summary>
        /// Offer letter timeout range in hours.
        /// </summary>
        public IntRange timoutRange = new IntRange(12, 42);

        /// <summary>
        /// Whether offer letters expire after a timeout period.
        /// </summary>
        public bool timeoutActive = true;

        /// <summary>
        /// Whether players can choose among all orbital trader kinds or receive one random kind.
        /// </summary>
        public bool canSelectTraderType = true;

        /// <summary>
        /// Whether the visiting offer incident may fire as a random storyteller event.
        /// </summary>
        public bool randomEventAllowed = true;

        /// <summary>
        /// Whether trader request fees scale dynamically with colony wealth.
        /// </summary>
        public bool considerColonyWealth = false;

        private string minBuff = string.Empty;
        private string maxBuff = string.Empty;
        private bool buffersInitialized;

        /// <summary>
        /// Returns an atomic, immutable snapshot of all current mod settings.
        /// </summary>
        /// <returns>A <see cref="CallATraderSettingsSnapshot"/> captured under lock.</returns>
        public CallATraderSettingsSnapshot GetSnapshot()
        {
            lock (syncLock)
            {
                return new CallATraderSettingsSnapshot(
                    absolutCostRange,
                    relativeCostRange,
                    delayRange,
                    cooldownRange,
                    timoutRange,
                    timeoutActive,
                    canSelectTraderType,
                    randomEventAllowed,
                    considerColonyWealth);
            }
        }

        /// <summary>
        /// Serializes and deserializes mod settings via RimWorld's Scribe system.
        /// </summary>
        public override void ExposeData()
        {
            lock (syncLock)
            {
                base.ExposeData();
                Scribe_Values.Look(ref absolutCostRange, Constants.COSTS_RANGE_ABS, absolutCostRange, true);
                Scribe_Values.Look(ref relativeCostRange, Constants.COSTS_RANGE_REL, relativeCostRange, true);
                Scribe_Values.Look(ref delayRange, Constants.DELAY_RANGE, delayRange, true);
                Scribe_Values.Look(ref cooldownRange, Constants.COOLDOWN_RANGE, cooldownRange, true);
                Scribe_Values.Look(ref timoutRange, Constants.TIMEOUT_RANGE, timoutRange, true);
                Scribe_Values.Look(ref timeoutActive, Constants.TIMEOUT_ACTIVE, timeoutActive, true);
                Scribe_Values.Look(ref canSelectTraderType, Constants.CAN_SELECT_KIND, canSelectTraderType, true);
                Scribe_Values.Look(ref randomEventAllowed, Constants.RANDOM_EVENT_ALLOWED, randomEventAllowed, true);
                Scribe_Values.Look(ref considerColonyWealth, Constants.CONSIDER_COLONY_WEALTH, considerColonyWealth, true);
                SyncCostBuffers();
            }
        }

        /// <summary>
        /// Renders the mod settings UI controls within <paramref name="rect"/>.
        /// </summary>
        /// <param name="rect">Target UI rectangle provided by RimWorld's mod settings dialog.</param>
        public void DoSettingsWindowContents(Rect rect)
        {
            lock (syncLock)
            {
                Listing_Standard list = new Listing_Standard();
                list.Begin(rect);

                list.CheckboxLabeled(
                    Constants.RANDOM_EVENT_ALLOWED.Translate(),
                    ref randomEventAllowed,
                    Constants.RANDOM_EVENT_ALLOWED_DESCRIPTION.Translate());
                list.CheckboxLabeled(
                    Constants.CAN_SELECT_KIND.Translate(),
                    ref canSelectTraderType,
                    Constants.CAN_SELECT_KIND_DESCRIPTION.Translate());
                list.CheckboxLabeled(
                    Constants.TIMEOUT_ACTIVE.Translate(),
                    ref timeoutActive,
                    Constants.TIMEOUT_ACTIVE_DESCRIPTION.Translate());

                bool previousConsiderColonyWealth = considerColonyWealth;
                list.CheckboxLabeled(
                    Constants.CONSIDER_COLONY_WEALTH.Translate(),
                    ref considerColonyWealth,
                    Constants.CONSIDER_COLONY_WEALTH_DESCRIPTION.Translate());
                bool wealthModeChanged = previousConsiderColonyWealth != considerColonyWealth;

                list.GapLine();
                DrawCostSettingsSection(list.GetRect(Text.LineHeight), wealthModeChanged);
                list.GapLine();

                list.Label(Constants.DELAY_RANGE.Translate(), tooltip: Constants.DELAY_RANGE_DESCRIPTION.Translate());
                list.IntRange(ref delayRange, BoundsDelayRange.min, BoundsDelayRange.max);

                list.Label(Constants.COOLDOWN_RANGE.Translate(), tooltip: Constants.COOLDOWN_RANGE_DESCRIPTION.Translate());
                list.IntRange(ref cooldownRange, BoundsCooldownRange.min, BoundsCooldownRange.max);

                if (timeoutActive)
                {
                    list.Label(Constants.TIMEOUT_RANGE.Translate(), tooltip: Constants.TIMEOUT_RANGE_DESCRIPTION.Translate());
                    list.IntRange(ref timoutRange, BoundsTimeoutRange.min, BoundsTimeoutRange.max);
                }

                list.End();
            }
        }

        private void DrawCostSettingsSection(Rect rowRect, bool wealthModeChanged)
        {
            if (!buffersInitialized || wealthModeChanged)
            {
                SyncCostBuffers();
            }

            string label = considerColonyWealth
                ? Constants.COSTS_RANGE_REL.Translate()
                : Constants.COSTS_RANGE_ABS.Translate();
            string tooltip = considerColonyWealth
                ? Constants.COSTS_RANGE_REL_DESCRIPTION.Translate()
                : Constants.COSTS_RANGE_ABS_DESCRIPTION.Translate();

            float columnWidth = rowRect.width / 3f;

            Rect labelRect = new Rect(rowRect.x, rowRect.y, columnWidth, rowRect.height);
            Widgets.Label(labelRect, label);
            TooltipHandler.TipRegion(labelRect, tooltip);

            Rect minRect = new Rect(rowRect.x + columnWidth, rowRect.y, columnWidth, rowRect.height);
            string previousMinBuffer = minBuff;
            minBuff = Widgets.TextField(minRect, minBuff);
            bool minInputChanged = !string.Equals(previousMinBuffer, minBuff, System.StringComparison.Ordinal);

            Rect maxRect = new Rect(rowRect.x + (2f * columnWidth), rowRect.y, columnWidth, rowRect.height);
            maxBuff = Widgets.TextField(maxRect, maxBuff);

            if (considerColonyWealth)
            {
                relativeCostRange = CostRangeParser.ParseRelativeRange(
                    ref minBuff,
                    ref maxBuff,
                    relativeCostRange,
                    minInputChanged);
            }
            else
            {
                absolutCostRange = CostRangeParser.ParseAbsoluteRange(
                    ref minBuff,
                    ref maxBuff,
                    absolutCostRange,
                    minInputChanged);
            }
        }

        private void SyncCostBuffers()
        {
            if (considerColonyWealth)
            {
                minBuff = CostRangeParser.FormatFloat(relativeCostRange.min);
                maxBuff = CostRangeParser.FormatFloat(relativeCostRange.max);
            }
            else
            {
                minBuff = CostRangeParser.FormatInt(absolutCostRange.min);
                maxBuff = CostRangeParser.FormatInt(absolutCostRange.max);
            }

            buffersInitialized = true;
        }
    }
}
