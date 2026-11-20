using System.Collections.Generic;
using System.Threading;
using RimWorld;
using Verse;
using Verse.AI;

namespace Arakos.CallATrader
{
    /// <summary>
    /// Job driver instructing a colonist to walk to a comms console, contact the Orbital Traders Hub,
    /// start the request cooldown, and queue an orbital trader visiting offer incident.
    /// </summary>
    public class JobDriver_CallATrader : JobDriver
    {
        private const int TalkDurationTicks = 200;
        private const int OfferRetryDurationTicks = GenDate.TicksPerDay * 2;
        private const int MinOfferDelayTicks = 1000;
        private const int MaxOfferDelayTicks = 6000;

        private int workDone;

        /// <summary>
        /// Serializes and deserializes job progress via RimWorld's Scribe system.
        /// </summary>
        public override void ExposeData()
        {
            base.ExposeData();
            int serializedWorkDone = Volatile.Read(ref workDone);
            Scribe_Values.Look(ref serializedWorkDone, "workDone", 0);
            Volatile.Write(ref workDone, serializedWorkDone);
        }

        /// <inheritdoc />
        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed);
        }

        /// <summary>
        /// Builds the queued visiting-offer incident for the given map using the mod's registered <see cref="IncidentDef"/>.
        /// </summary>
        /// <param name="targetMap">Target colony map.</param>
        /// <param name="currentTicksGame">Current game tick.</param>
        /// <param name="delayTicks">Delay in ticks before the offer letter arrives.</param>
        /// <returns>A forced, retry-enabled <see cref="QueuedIncident"/>.</returns>
        public static QueuedIncident CreateOfferIncident(Map targetMap, int currentTicksGame, int delayTicks)
        {
            return CreateOfferIncident(
                DefDatabase<IncidentDef>.GetNamed(Constants.INCIDENT_DEF_NAME),
                targetMap,
                currentTicksGame,
                delayTicks);
        }

        /// <summary>
        /// Builds the queued visiting-offer incident for the given map using an explicitly supplied <paramref name="incidentDef"/>.
        /// </summary>
        /// <param name="incidentDef">Visiting offer incident definition.</param>
        /// <param name="targetMap">Target colony map.</param>
        /// <param name="currentTicksGame">Current game tick.</param>
        /// <param name="delayTicks">Delay in ticks before the offer letter arrives.</param>
        /// <returns>A forced, retry-enabled <see cref="QueuedIncident"/>.</returns>
        public static QueuedIncident CreateOfferIncident(
            IncidentDef incidentDef,
            Map targetMap,
            int currentTicksGame,
            int delayTicks)
        {
            IncidentParms parms = new IncidentParms
            {
                target = targetMap,
                forced = true
            };
            FiringIncident firingIncident = new FiringIncident(incidentDef, null, parms);
            return new QueuedIncident(firingIncident, currentTicksGame + delayTicks, OfferRetryDurationTicks);
        }

        /// <inheritdoc />
        protected override IEnumerable<Toil> MakeNewToils()
        {
            Building_CommsConsole commsConsole = job.targetA.Thing as Building_CommsConsole;
            this.FailOnDespawnedNullOrForbidden(TargetIndex.A)
                .FailOn(() => commsConsole == null || !commsConsole.CanUseCommsNow)
                // Only fail on cooldown before the call finishes; otherwise tickAction sets the cooldown
                // and would abort completion on the next tick.
                .FailOn(() =>
                {
                    if (Volatile.Read(ref workDone) >= TalkDurationTicks)
                    {
                        return false;
                    }

                    CallATraderState state = CallATrader.state;
                    TickManager tickManager = Find.TickManager;
                    return state != null && tickManager != null && state.IsOnCooldown(tickManager.TicksAbs);
                });

            Toil talkToTrader = new Toil
            {
                defaultDuration = TalkDurationTicks,
                defaultCompleteMode = ToilCompleteMode.Never
            };

            talkToTrader.WithProgressBar(
                TargetIndex.A,
                () => (float)Volatile.Read(ref workDone) / talkToTrader.defaultDuration);
            talkToTrader.AddEndCondition(
                () => Volatile.Read(ref workDone) < talkToTrader.defaultDuration
                    ? JobCondition.Ongoing
                    : JobCondition.Succeeded);
            talkToTrader.tickAction = () =>
            {
                int currentWork = Interlocked.Increment(ref workDone);
                if (currentWork < talkToTrader.defaultDuration)
                {
                    return;
                }

                // Call completed: put the hub on cooldown and schedule the visiting offer incident.
                CallATraderSettingsSnapshot settingsSnapshot = CallATrader.settings.GetSnapshot();
                int cooldownTicks = settingsSnapshot.CooldownRange.RandomInRange * GenDate.TicksPerDay;
                TickManager tickManager = Find.TickManager;

                if (tickManager != null)
                {
                    CallATrader.state?.SetCooldownFrom(tickManager.TicksAbs, cooldownTicks);
                    Find.Storyteller.incidentQueue.Add(
                        CreateOfferIncident(base.Map, tickManager.TicksGame, Rand.Range(MinOfferDelayTicks, MaxOfferDelayTicks)));
                }

                Messages.Message(
                    Constants.JOB_INFO_SUCCESS.Translate(
                        GenDate.ToStringTicksToPeriod(cooldownTicks, allowSeconds: false, canUseDecimals: false)),
                    commsConsole,
                    MessageTypeDefOf.NeutralEvent,
                    false);
            };

            yield return Toils_Reserve.Reserve(TargetIndex.A);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.InteractionCell);
            yield return talkToTrader;
            yield return Toils_Reserve.Release(TargetIndex.A);
        }
    }
}
