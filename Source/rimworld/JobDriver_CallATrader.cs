using RimWorld;
using UnityEngine;
using System.Collections.Generic;
using Verse;
using Verse.AI;
using System;
using RimWorld.QuestGen;

namespace Arakos.CallATrader
{

    public class JobDriver_CallATrader : JobDriver
    {

        private const int TalkDurationTicks = 200;
        private const int OfferRetryDurationTicks = GenDate.TicksPerDay * 2;

        int workDone = 0;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref workDone, "workDone", 0);
        }

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed);
        }

        /// <summary>
        /// Builds the queued visiting-offer incident for the given map.
        /// </summary>
        public static QueuedIncident CreateOfferIncident(Map targetMap, int currentTicksGame, int delayTicks)
        {
            IncidentParms parms = new IncidentParms
            {
                target = targetMap,
                forced = true
            };
            FiringIncident firingIncident = new FiringIncident(
                DefDatabase<IncidentDef>.GetNamed(Constants.INCIDENT_DEF_NAME),
                null,
                parms);
            return new QueuedIncident(firingIncident, currentTicksGame + delayTicks, OfferRetryDurationTicks);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            Building_CommsConsole commsConsole = this.job.targetA.Thing as Building_CommsConsole;
            this.FailOnDespawnedNullOrForbidden(TargetIndex.A)
                .FailOn(() => commsConsole == null || !commsConsole.CanUseCommsNow)
                // Only fail on cooldown before the call finishes; otherwise tickAction sets the cooldown and would abort completion on the next tick.
                .FailOn(() => this.workDone < TalkDurationTicks && CallATrader.state.traderRequestActionDisabledUntil > Find.TickManager.TicksAbs);

            Toil talkToTrader = new Toil
            {
                defaultDuration = TalkDurationTicks,
                defaultCompleteMode = ToilCompleteMode.Never
            };

            talkToTrader.WithProgressBar(TargetIndex.A, () => (float)this.workDone / (float)talkToTrader.defaultDuration);
            talkToTrader.AddEndCondition(() => this.workDone < talkToTrader.defaultDuration ? JobCondition.Ongoing : JobCondition.Succeeded);
            talkToTrader.tickAction = () => 
            {
                this.workDone++;
                if (this.workDone < talkToTrader.defaultDuration)
                {
                    return;
                }

                // call finished so disable the action to call again for a set amount of time
                int cooldown = CallATrader.settings.cooldownRange.RandomInRange * GenDate.TicksPerDay;
                CallATrader.state.traderRequestActionDisabledUntil = Find.TickManager.TicksAbs + cooldown;

                // queue the 'trader visiting offer' incident
                Find.Storyteller.incidentQueue.Add(
                    CreateOfferIncident(base.Map, Find.TickManager.TicksGame, Rand.Range(1000, 6000)));

                // send info message so player knowns something is about to happen
                Messages.Message((Constants.MOD_PREFIX + ".job.infomessage.success").Translate(GenDate.ToStringTicksToPeriod(cooldown, allowSeconds: false, canUseDecimals: false)),
                    commsConsole, MessageTypeDefOf.NeutralEvent, false);
            };

            yield return Toils_Reserve.Reserve(TargetIndex.A);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.InteractionCell);
            yield return talkToTrader;
            yield return Toils_Reserve.Release(TargetIndex.A);
            yield break;
        }
    }
}
