using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Arakos.CallATrader
{
    /// <summary>
    /// Harmony patch injecting the Orbital Traders Hub target into the comms console's communication targets.
    /// </summary>
    [HarmonyPatch(typeof(Building_CommsConsole), nameof(Building_CommsConsole.GetCommTargets))]
    public static class Building_CommsConsole_Patch
    {
        private static readonly ICommunicable CallTraderCommunicable = new ICommunicable_OrbitalTradersHub();
        private static readonly ICommunicable[] FallbackTargets = new[] { CallTraderCommunicable };

        /// <summary>
        /// Postfix for <see cref="Building_CommsConsole.GetCommTargets"/> that appends the stateless
        /// <see cref="ICommunicable_OrbitalTradersHub"/> instance to the returned targets.
        /// </summary>
        /// <param name="myPawn">Pawn inspecting the comms console (unused).</param>
        /// <param name="__result">Original enumerable of communication targets returned by RimWorld.</param>
        [HarmonyPostfix]
        public static void GetCommTargetsPatch(Pawn myPawn, ref IEnumerable<ICommunicable> __result)
        {
            __result = __result == null
                ? FallbackTargets
                : AppendTarget(__result, CallTraderCommunicable);
        }

        private static IEnumerable<ICommunicable> AppendTarget(
            IEnumerable<ICommunicable> existingTargets,
            ICommunicable additionalTarget)
        {
            foreach (ICommunicable target in existingTargets)
            {
                yield return target;
            }

            yield return additionalTarget;
        }
    }
}
