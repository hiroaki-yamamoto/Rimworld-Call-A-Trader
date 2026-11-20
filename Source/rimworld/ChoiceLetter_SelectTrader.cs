using System.Collections.Generic;
using System.Threading;
using RimWorld;
using Verse;

namespace Arakos.CallATrader
{
    /// <summary>
    /// Interactive choice letter allowing the player to pay silver to schedule an orbital trader arrival.
    /// </summary>
    public class ChoiceLetter_SelectTrader : ChoiceLetter
    {
        private const int ArrivalRetryDurationTicks = GenDate.TicksPerDay * 2;

        private readonly Lock syncLock = new Lock();

        private Map map;
        private int fee;
        private int delay;
        private bool canSelectTraderType;

        /// <summary>
        /// Initializes an empty <see cref="ChoiceLetter_SelectTrader"/> for Scribe deserialization.
        /// </summary>
        public ChoiceLetter_SelectTrader()
        {
        }

        /// <summary>
        /// Initializes a new trader selection offer letter for <paramref name="map"/> using an atomic snapshot of current settings.
        /// </summary>
        /// <param name="map">Target colony map receiving the orbital trader offer.</param>
        public ChoiceLetter_SelectTrader(Map map)
        {
            CallATraderSettingsSnapshot settingsSnapshot = CallATrader.settings.GetSnapshot();

            base.def = DefDatabase<LetterDef>.GetNamed(Constants.LETTER_DEF_NAME);
            base.ID = Find.UniqueIDsManager.GetNextLetterID();

            int calculatedDelay = settingsSnapshot.DelayRange.RandomInRange * GenDate.TicksPerDay;
            float colonyWealth = map?.wealthWatcher?.WealthTotal ?? 0f;
            int calculatedFee = TraderOfferUtility.CalculateFee(
                in settingsSnapshot,
                colonyWealth,
                settingsSnapshot.RelativeCostRange.RandomInRange,
                settingsSnapshot.AbsoluteCostRange.RandomInRange);

            lock (syncLock)
            {
                this.map = map;
                this.delay = calculatedDelay;
                this.canSelectTraderType = settingsSnapshot.CanSelectTraderType;
                this.fee = calculatedFee;
            }

            base.Label = Constants.TRADER_LETTER_LABEL.Translate();
            TaggedString letterText = Constants.TRADER_LETTER_TEXT.Translate(
                GenDate.ToStringTicksToPeriod(calculatedDelay, allowSeconds: false, canUseDecimals: false),
                calculatedFee);

            if (settingsSnapshot.TimeoutActive)
            {
                int letterTimeout = settingsSnapshot.TimeoutRange.RandomInRange * GenDate.TicksPerHour;
                letterText += "\n\n" + Constants.TRADER_LETTER_TIMEOUT.Translate(
                    GenDate.ToStringTicksToPeriod(letterTimeout, allowSeconds: false, canUseDecimals: false));
                StartTimeout(letterTimeout);
            }

            // Append a helpful hint when insufficient silver is currently inside orbital trade beacon coverage.
            int availableSilver = TraderOfferUtility.CountLaunchableSilver(map);
            if (availableSilver < calculatedFee)
            {
                letterText += "\n\n\n" + Constants.TRADER_LETTER_NO_FUNDS.Translate();
            }

            base.Text = letterText;
        }

        /// <summary>
        /// Serializes and deserializes letter fields via RimWorld's Scribe system.
        /// </summary>
        public override void ExposeData()
        {
            lock (syncLock)
            {
                base.ExposeData();
                Scribe_References.Look(ref map, "map");
                Scribe_Values.Look(ref fee, "fee");
                Scribe_Values.Look(ref delay, "delay");
                Scribe_Values.Look(ref canSelectTraderType, "canSelectTraderType");
            }
        }

        /// <summary>
        /// Gets the dialog options presented when the player opens the letter.
        /// </summary>
        /// <remarks>
        /// Computes available launchable silver once before iterating trader options, reducing time complexity
        /// from O(K * M) to O(K + M) where K is the number of orbital trader kinds and M is the number of beacon-covered items.
        /// </remarks>
        public override IEnumerable<DiaOption> Choices
        {
            get
            {
                // Archived letters only display the default close action.
                if (base.ArchivedOnly)
                {
                    yield return base.Option_Close;
                    yield break;
                }

                Map currentMap;
                int currentFee;
                int currentDelay;
                bool allowSelectType;
                lock (syncLock)
                {
                    currentMap = map;
                    currentFee = fee;
                    currentDelay = delay;
                    allowSelectType = canSelectTraderType;
                }

                List<TraderKindDef> orbitalTraderDefs = TraderOfferUtility.GetOrbitalTraderDefs(
                    DefDatabase<TraderKindDef>.AllDefsListForReading);

                // Re-verify game conditions before presenting trader options; sends a refusal notice if invalid.
                if (IncidentWorker_OrbitalTraderVisitingOffer.TryExecuteWorkerInternal(
                    currentMap,
                    orbitalTraderDefs,
                    IncidentWorker_OrbitalTraderVisitingOffer.IncidentTrigger.LETTER_EVENT))
                {
                    yield return CreateDiaOption(Constants.TRADER_LETTER_ERROR_OK.Translate());
                    yield break;
                }

                // Count available silver and format the disabled label once for all trader choices (O(M) instead of O(K * M)).
                int availableSilver = TraderOfferUtility.CountLaunchableSilver(currentMap);
                string disabledReason = availableSilver < currentFee
                    ? (string)Constants.TRADER_LETTER_DISABLED.Translate(availableSilver, currentFee)
                    : null;

                if (!allowSelectType)
                {
                    yield return CreateTraderOption(
                        orbitalTraderDefs.RandomElement(),
                        currentMap,
                        currentFee,
                        currentDelay,
                        disabledReason);
                }
                else
                {
                    for (int i = 0; i < orbitalTraderDefs.Count; i++)
                    {
                        yield return CreateTraderOption(
                            orbitalTraderDefs[i],
                            currentMap,
                            currentFee,
                            currentDelay,
                            disabledReason);
                    }
                }

                yield return CreateDiaOption(Constants.TRADER_LETTER_REFUSE.Translate());
                yield return base.Option_Postpone;
            }
        }

        /// <summary>
        /// Builds a forced, retry-enabled queued incident for the requested orbital trader arrival
        /// using <see cref="IncidentDefOf.OrbitalTraderArrival"/>.
        /// </summary>
        /// <param name="targetMap">Target colony map.</param>
        /// <param name="traderKindDef">Requested orbital trader kind.</param>
        /// <param name="currentTicksGame">Current game tick.</param>
        /// <param name="delayTicks">Delay in ticks before the trader arrives.</param>
        /// <returns>A configured <see cref="QueuedIncident"/> ready to add to the storyteller incident queue.</returns>
        public static QueuedIncident CreateArrivalIncident(
            Map targetMap,
            TraderKindDef traderKindDef,
            int currentTicksGame,
            int delayTicks)
        {
            return CreateArrivalIncident(
                IncidentDefOf.OrbitalTraderArrival,
                targetMap,
                traderKindDef,
                currentTicksGame,
                delayTicks);
        }

        /// <summary>
        /// Builds a forced, retry-enabled queued incident for the requested orbital trader arrival
        /// using an explicitly supplied <paramref name="incidentDef"/>.
        /// </summary>
        /// <param name="incidentDef">Incident definition to schedule.</param>
        /// <param name="targetMap">Target colony map.</param>
        /// <param name="traderKindDef">Requested orbital trader kind.</param>
        /// <param name="currentTicksGame">Current game tick.</param>
        /// <param name="delayTicks">Delay in ticks before the trader arrives.</param>
        /// <returns>A configured <see cref="QueuedIncident"/> ready to add to the storyteller incident queue.</returns>
        public static QueuedIncident CreateArrivalIncident(
            IncidentDef incidentDef,
            Map targetMap,
            TraderKindDef traderKindDef,
            int currentTicksGame,
            int delayTicks)
        {
            IncidentParms parms = new IncidentParms
            {
                target = targetMap,
                traderKind = traderKindDef,
                // Bypass random-incident restrictions (refire cooldowns, target tags on gravships, active weather/conditions)
                // because the player explicitly requested and paid for this trader arrival.
                forced = true
            };

            return new QueuedIncident(
                new FiringIncident(incidentDef, null, parms),
                currentTicksGame + delayTicks,
                ArrivalRetryDurationTicks);
        }

        private DiaOption CreateTraderOption(
            TraderKindDef traderKindDef,
            Map targetMap,
            int offerFee,
            int offerDelay,
            string disabledReason)
        {
            DiaOption payForTrader = CreateDiaOption(
                Constants.TRADER_LETTER_ACCEPT.Translate(traderKindDef.label, offerFee));
            payForTrader.action = () =>
            {
                Find.LetterStack.RemoveLetter(this);
                Find.Storyteller.incidentQueue.Add(
                    CreateArrivalIncident(targetMap, traderKindDef, Find.TickManager.TicksGame, offerDelay));

                if (offerFee > 0)
                {
                    TradeUtility.LaunchSilver(targetMap, offerFee);
                    Messages.Message(
                        Constants.TRADER_LETTER_PAID.Translate(offerFee),
                        null,
                        MessageTypeDefOf.NeutralEvent,
                        true);
                }
            };

            if (disabledReason != null)
            {
                payForTrader.Disable(disabledReason);
            }

            return payForTrader;
        }

        private DiaOption CreateDiaOption(TaggedString label)
        {
            return new DiaOption(label)
            {
                action = () => Find.LetterStack.RemoveLetter(this),
                resolveTree = true
            };
        }
    }
}
