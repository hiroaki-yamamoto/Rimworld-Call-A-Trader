using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using Verse;

namespace Arakos.CallATrader
{
    public class ChoiceLetter_SelectTrader : ChoiceLetter
    {
        static readonly string TRADER_LETTER = ".traderletter.";
        private const int ArrivalRetryDurationTicks = GenDate.TicksPerDay * 2;

        private Map map;

        private int fee;

        private int delay;

        private bool canSelectTraderType;

        public ChoiceLetter_SelectTrader()
        {
        }

        public ChoiceLetter_SelectTrader(Map map)
        {
            base.def = DefDatabase<LetterDef>.GetNamed(Constants.LETTER_DEF_NAME);
            base.ID = Find.UniqueIDsManager.GetNextLetterID();

            this.map = map;
            this.delay = CallATrader.settings.delayRange.RandomInRange * GenDate.TicksPerDay;
            this.canSelectTraderType = CallATrader.settings.canSelectTraderType;
            this.fee = CalcFee(map);

            base.Label = (Constants.MOD_PREFIX + TRADER_LETTER + "label").Translate();
            base.Text = (Constants.MOD_PREFIX + TRADER_LETTER + "text").Translate(GenDate.ToStringTicksToPeriod(delay, allowSeconds: false, canUseDecimals: false), fee);

            // set timeout if avtive
            if (CallATrader.settings.timeoutActive)
            {
                int letterTimeout = CallATrader.settings.timoutRange.RandomInRange * GenDate.TicksPerHour;
                base.Text = base.Text + "\n\n"
                    + (Constants.MOD_PREFIX + TRADER_LETTER + "timeout").Translate(GenDate.ToStringTicksToPeriod(letterTimeout, allowSeconds: false, canUseDecimals: false));
                StartTimeout(letterTimeout);
            }

            // if there are non sufficient silver funds available when the latter is generated
            // add a hint that the silver must be in range of an active orbital trade beacon
            int availableSilver = TradeUtility.AllLaunchableThingsForTrade(map)
                .Where(t => t.def == ThingDefOf.Silver)
                .Sum(t => t.stackCount);
            if (availableSilver < this.fee)
            {
                base.Text = base.Text + "\n\n\n" + (Constants.MOD_PREFIX + TRADER_LETTER + "nofunds").Translate();
            }
        }

        private int CalcFee(Map map)
        {
            int res;
            if (CallATrader.settings.considerColonyWealth)
            {
                res = (int)(map.wealthWatcher.WealthTotal * CallATrader.settings.relativeCostRange.RandomInRange / 100f);
            }
            else
            {
                res = (CallATrader.settings.absolutCostRange.RandomInRange / 10) * 10;
            }
            return res;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref map, "map");
            Scribe_Values.Look(ref fee, "fee");
            Scribe_Values.Look(ref delay, "delay");
            Scribe_Values.Look(ref canSelectTraderType, "canSelectTraderType");
        }


        public override IEnumerable<DiaOption> Choices
        {
            get
            {
                // letter is opend from letter archive by player just display the default close option
                if (base.ArchivedOnly)
                {
                    yield return base.Option_Close;
                    yield break;
                }

                IList<TraderKindDef> orbitalTraderDefs = DefDatabase<TraderKindDef>.AllDefsListForReading.FindAll(def => def.orbital);

                // check game conditions still allow triggering the offer event now to determine if trader selection can continue
                // if not a refusal notice will be send here as well
                if (IncidentWorker_OrbitalTraderVisitingOffer.TryExecuteWorkerInternal(
                    this.map, orbitalTraderDefs, IncidentWorker_OrbitalTraderVisitingOffer.IncidentTrigger.LETTER_EVENT))
                {
                    yield return CreateDiaOption((Constants.MOD_PREFIX + TRADER_LETTER + "error.ok").Translate());
                    yield break;
                }

                if (!this.canSelectTraderType)
                {
                    orbitalTraderDefs = new TraderKindDef[] { orbitalTraderDefs.RandomElement() };
                }

                foreach (TraderKindDef traderKindDef in orbitalTraderDefs)
                {
                    DiaOption payForTrader = CreateDiaOption((Constants.MOD_PREFIX + TRADER_LETTER + "accept").Translate(traderKindDef.label, fee));
                    payForTrader.action = () =>
                    {
                        Find.LetterStack.RemoveLetter(this);

                        Find.Storyteller.incidentQueue.Add(CreateArrivalIncident(map, traderKindDef, Find.TickManager.TicksGame, delay));

                        if (fee > 0)
                        {
                            TradeUtility.LaunchSilver(map, fee);
                            Messages.Message((Constants.MOD_PREFIX + TRADER_LETTER + "payed").Translate(fee), null, MessageTypeDefOf.NeutralEvent, true);
                        }

                    };

                    int availableSilver = TradeUtility.AllLaunchableThingsForTrade(map)
                        .Where(t => t.def == ThingDefOf.Silver)
                        .Sum(t => t.stackCount);
                    if (availableSilver < fee)
                    {
                        payForTrader.Disable((Constants.MOD_PREFIX + TRADER_LETTER + "disabled").Translate(availableSilver, fee));
                    }

                    yield return payForTrader;
                }

                yield return CreateDiaOption((Constants.MOD_PREFIX + TRADER_LETTER + "refuse").Translate());
                yield return base.Option_Postpone;
                yield break;
            }
        }

        /// <summary>
        /// Builds a forced, retry-enabled queued incident for the requested orbital trader arrival.
        /// </summary>
        public static QueuedIncident CreateArrivalIncident(Map targetMap, TraderKindDef traderKindDef, int currentTicksGame, int delayTicks)
        {
            IncidentParms parms = new IncidentParms()
            {
                target = targetMap,
                traderKind = traderKindDef,
                // Bypass random-incident restrictions (refire cooldowns, target tags on gravships, active weather/conditions)
                // because the player explicitly requested and paid for this trader arrival.
                forced = true
            };

            return new QueuedIncident(
                new FiringIncident(IncidentDefOf.OrbitalTraderArrival, null, parms),
                currentTicksGame + delayTicks,
                ArrivalRetryDurationTicks);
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
