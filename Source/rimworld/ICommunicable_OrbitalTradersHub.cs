using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace Arakos.CallATrader
{
    /// <summary>
    /// Stateless <see cref="ICommunicable"/> target representing the Orbital Traders Hub in the comms console menu.
    /// </summary>
    public class ICommunicable_OrbitalTradersHub : ICommunicable
    {
        /// <summary>
        /// Builds the comms console float menu option for calling the Orbital Traders Hub.
        /// </summary>
        /// <remarks>
        /// Invoked every frame while the comms console options menu is open; avoids unnecessary allocations
        /// and translations when the action is currently on cooldown.
        /// </remarks>
        /// <param name="console">The comms console building being interacted with.</param>
        /// <param name="negotiator">The colonist selected to operate the comms console.</param>
        /// <returns>An enabled or cooldown-disabled <see cref="FloatMenuOption"/>.</returns>
        public FloatMenuOption CommFloatMenuOption(Building_CommsConsole console, Pawn negotiator)
        {
            CallATraderState state = CallATrader.state;
            TickManager tickManager = Find.TickManager;
            int disabledForTicks = state != null && tickManager != null
                ? state.GetRemainingCooldownTicks(tickManager.TicksAbs)
                : 0;

            if (disabledForTicks > 0)
            {
                FloatMenuOption disabledOption = new FloatMenuOption(
                    Constants.CONSOLE_LABEL_DISABLED.Translate(GenDate.ToStringTicksToPeriod(disabledForTicks, shortForm: false)),
                    null,
                    Textures.ORBITAL_TRADER_HUB_ICON,
                    Color.white,
                    MenuOptionPriority.Default);
                disabledOption.Disabled = true;
                return disabledOption;
            }

            FloatMenuOption callTraderOption = new FloatMenuOption(
                Constants.CONSOLE_LABEL.Translate(),
                () => negotiator.jobs.TryTakeOrderedJob(
                    JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed(Constants.JOB_DEF_NAME, true), console),
                    JobTag.MiscWork),
                Textures.ORBITAL_TRADER_HUB_ICON,
                Color.white,
                MenuOptionPriority.Default);

            // Decorates the option with reservation information if another pawn is already using the console.
            FloatMenuUtility.DecoratePrioritizedTask(callTraderOption, negotiator, console);
            return callTraderOption;
        }

        /// <inheritdoc />
        public string GetCallLabel()
        {
            return string.Empty;
        }

        /// <inheritdoc />
        public Faction GetFaction()
        {
            return null;
        }

        /// <inheritdoc />
        public string GetInfoText()
        {
            return string.Empty;
        }

        /// <inheritdoc />
        public void TryOpenComms(Pawn negotiator)
        {
            // Ordering the custom CallATrader job is handled directly by CommFloatMenuOption.
        }
    }
}
