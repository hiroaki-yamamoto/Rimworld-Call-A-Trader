using System.Collections.Generic;
using RimWorld;
using Verse;

namespace Arakos.CallATrader
{
    /// <summary>
    /// Incident worker that validates orbital trader availability and delivers either a trader selection
    /// choice letter or a refusal notice to the player.
    /// </summary>
    public class IncidentWorker_OrbitalTraderVisitingOffer : IncidentWorker
    {
        internal const int MaxPassingShips = 5;

        /// <summary>
        /// Indicates which source triggered an orbital trader visiting offer evaluation.
        /// </summary>
        public enum IncidentTrigger
        {
            /// <summary>
            /// Triggered spontaneously by the storyteller as a random event.
            /// </summary>
            RANDOM_EVENT,

            /// <summary>
            /// Triggered explicitly by the player calling from a comms console.
            /// </summary>
            PLAYER_EVENT,

            /// <summary>
            /// Re-evaluated while rendering choices inside an existing <see cref="ChoiceLetter_SelectTrader"/>.
            /// </summary>
            LETTER_EVENT
        }

        /// <inheritdoc />
        protected override bool CanFireNowSub(IncidentParms parms)
        {
            return parms.forced || CallATrader.settings.GetSnapshot().RandomEventAllowed;
        }

        /// <inheritdoc />
        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            return TryExecuteWorkerInternal(
                parms.target as Map,
                DefDatabase<TraderKindDef>.AllDefsListForReading,
                parms.forced ? IncidentTrigger.PLAYER_EVENT : IncidentTrigger.RANDOM_EVENT);
        }

        /// <summary>
        /// Validates offer conditions and delivers either a refusal notice or a trader selection letter when appropriate.
        /// </summary>
        /// <param name="map">Target colony map.</param>
        /// <param name="orbitalTraderDefs">Candidate trader definitions to check for orbital traders.</param>
        /// <param name="eventTrigger">Context indicating whether the call originated from a random event, player call, or letter check.</param>
        /// <returns><c>true</c> if a letter (offer or refusal) was sent to the letter stack; otherwise <c>false</c>.</returns>
        public static bool TryExecuteWorkerInternal(Map map, IList<TraderKindDef> orbitalTraderDefs, IncidentTrigger eventTrigger)
        {
            string displayableError = GetDisplayableError(map, orbitalTraderDefs);
            Letter letter = null;

            // Suppress refusal letters for non-interactive random triggers so players are not confused by unsolicited refusals.
            if (displayableError != null && eventTrigger != IncidentTrigger.RANDOM_EVENT)
            {
                letter = LetterMaker.MakeLetter(
                    Constants.INCIDENT_REFUSAL_LABEL.Translate(),
                    Constants.INCIDENT_REFUSAL_BASE.Translate() + "\n\n" + displayableError,
                    LetterDefOf.NeutralEvent);
            }

            // Deliver the trader selection letter when valid and not already inside the letter's own Choices check.
            if (displayableError == null && eventTrigger != IncidentTrigger.LETTER_EVENT)
            {
                letter = new ChoiceLetter_SelectTrader(map);
            }

            if (letter != null)
            {
                Find.LetterStack.ReceiveLetter(letter);
                return true;
            }

            return false;
        }

        /// <summary>
        /// Evaluates map and trader conditions and returns a localized refusal explanation if an offer cannot proceed.
        /// </summary>
        /// <param name="map">Target colony map.</param>
        /// <param name="orbitalTraderDefs">Candidate trader definitions.</param>
        /// <returns>A localized error message if conditions fail; otherwise <c>null</c>.</returns>
        public static string GetDisplayableError(Map map, IList<TraderKindDef> orbitalTraderDefs)
        {
            OfferValidationStatus status = TraderOfferUtility.ValidateOfferConditions(
                map,
                orbitalTraderDefs,
                MaxPassingShips);

            switch (status)
            {
                case OfferValidationStatus.NoOrbitalTradersAvailable:
                    return Constants.INCIDENT_REFUSAL_NO_ORBITAL_TRADERS.Translate();
                case OfferValidationStatus.TooManyTraders:
                    return Constants.INCIDENT_REFUSAL_TOO_MANY_TRADERS.Translate(MaxPassingShips);
                default:
                    return null;
            }
        }
    }
}
