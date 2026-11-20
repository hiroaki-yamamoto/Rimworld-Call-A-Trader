using UnityEngine;
using Verse;

namespace Arakos.CallATrader
{
    /// <summary>
    /// Compile-time constant identifiers, def names, and localization keys used by Call A Trader.
    /// </summary>
    /// <remarks>
    /// Never change existing setting or def key values because user-side saved settings and savegames depend on them.
    /// </remarks>
    public static class Constants
    {
        internal const string HARMONY_ID = "arakos.callatrader.acat.callatrader";

        // Never change any of these constants because user-side saved data (settings, savegames) rely on them.
        internal const string MOD_PREFIX = "acat";
        internal const string DESCRIPTION = ".description";

        internal const string MODNAME = MOD_PREFIX + ".modname";
        internal const string COSTS_RANGE_ABS = MOD_PREFIX + ".costsrange";
        internal const string COSTS_RANGE_ABS_DESCRIPTION = COSTS_RANGE_ABS + DESCRIPTION;
        internal const string COSTS_RANGE_REL = MOD_PREFIX + ".costsrange.relative";
        internal const string COSTS_RANGE_REL_DESCRIPTION = COSTS_RANGE_REL + DESCRIPTION;
        internal const string DELAY_RANGE = MOD_PREFIX + ".delayrange";
        internal const string DELAY_RANGE_DESCRIPTION = DELAY_RANGE + DESCRIPTION;
        internal const string COOLDOWN_RANGE = MOD_PREFIX + ".cooldownrange";
        internal const string COOLDOWN_RANGE_DESCRIPTION = COOLDOWN_RANGE + DESCRIPTION;
        internal const string TIMEOUT_RANGE = MOD_PREFIX + ".timeoutrange";
        internal const string TIMEOUT_RANGE_DESCRIPTION = TIMEOUT_RANGE + DESCRIPTION;
        internal const string TIMEOUT_ACTIVE = MOD_PREFIX + ".timeoutactive";
        internal const string TIMEOUT_ACTIVE_DESCRIPTION = TIMEOUT_ACTIVE + DESCRIPTION;
        internal const string CAN_SELECT_KIND = MOD_PREFIX + ".canselectkind";
        internal const string CAN_SELECT_KIND_DESCRIPTION = CAN_SELECT_KIND + DESCRIPTION;
        internal const string RANDOM_EVENT_ALLOWED = MOD_PREFIX + ".randomeventallowed";
        internal const string RANDOM_EVENT_ALLOWED_DESCRIPTION = RANDOM_EVENT_ALLOWED + DESCRIPTION;
        internal const string CONSIDER_COLONY_WEALTH = MOD_PREFIX + ".considercolonywealth";
        internal const string CONSIDER_COLONY_WEALTH_DESCRIPTION = CONSIDER_COLONY_WEALTH + DESCRIPTION;

        internal const string CONSOLE_LABEL = MOD_PREFIX + ".console.label";
        internal const string CONSOLE_LABEL_DISABLED = MOD_PREFIX + ".console.label.disabled";
        internal const string JOB_INFO_SUCCESS = MOD_PREFIX + ".job.infomessage.success";

        private const string INCIDENT_PREFIX = MOD_PREFIX + ".incident.";
        internal const string INCIDENT_REFUSAL_LABEL = INCIDENT_PREFIX + "refusal.label";
        internal const string INCIDENT_REFUSAL_BASE = INCIDENT_PREFIX + "refusal.base";
        internal const string INCIDENT_REFUSAL_TOO_MANY_TRADERS = INCIDENT_PREFIX + "refusal.toomanytraders";
        internal const string INCIDENT_REFUSAL_NO_ORBITAL_TRADERS = INCIDENT_PREFIX + "refusal.noorbitaltradersavailable";

        private const string TRADER_LETTER_PREFIX = MOD_PREFIX + ".traderletter.";
        internal const string TRADER_LETTER_LABEL = TRADER_LETTER_PREFIX + "label";
        internal const string TRADER_LETTER_TEXT = TRADER_LETTER_PREFIX + "text";
        internal const string TRADER_LETTER_TIMEOUT = TRADER_LETTER_PREFIX + "timeout";
        internal const string TRADER_LETTER_NO_FUNDS = TRADER_LETTER_PREFIX + "nofunds";
        internal const string TRADER_LETTER_ACCEPT = TRADER_LETTER_PREFIX + "accept";
        internal const string TRADER_LETTER_REFUSE = TRADER_LETTER_PREFIX + "refuse";
        internal const string TRADER_LETTER_DISABLED = TRADER_LETTER_PREFIX + "disabled";
        internal const string TRADER_LETTER_ERROR_OK = TRADER_LETTER_PREFIX + "error.ok";
        internal const string TRADER_LETTER_PAID = TRADER_LETTER_PREFIX + "payed";

        internal const string JOB_DEF_NAME = MOD_PREFIX + "_CallTraderJob";
        internal const string LETTER_DEF_NAME = MOD_PREFIX + "_SelectTraderLetter";
        internal const string INCIDENT_DEF_NAME = MOD_PREFIX + "_OrbitalTraderVisitingOffer";
    }

    /// <summary>
    /// Cached UI textures loaded on RimWorld startup.
    /// </summary>
    [StaticConstructorOnStartup]
    public static class Textures
    {
        /// <summary>
        /// Icon displayed beside the Orbital Traders Hub option in the comms console menu.
        /// </summary>
        public static readonly Texture2D ORBITAL_TRADER_HUB_ICON = ContentFinder<Texture2D>.Get("orbital_trader_hub_icon", true);
    }
}
