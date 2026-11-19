using RimWorld;
using System.Threading;
using Verse;

namespace Arakos.CallATrader
{
    public class CallATraderState : GameComponent
    {
        private static CallATraderState instance;
        private readonly Lock syncLock = new Lock();

        private int _traderRequestActionDisabledUntil = 0;
        public int traderRequestActionDisabledUntil
        {
            get
            {
                lock (syncLock)
                {
                    int cooldownMax = Find.TickManager.TicksAbs + (CallATrader.settings.cooldownRange.max * GenDate.TicksPerDay);
                    if (_traderRequestActionDisabledUntil >= cooldownMax)
                    {
                        _traderRequestActionDisabledUntil = cooldownMax;
                    }
                    return _traderRequestActionDisabledUntil;
                }
            }
            set
            {
                lock (syncLock)
                {
                    _traderRequestActionDisabledUntil = value;
                }
            }
        }

        public CallATraderState(Game game)
        {
            Volatile.Write(ref instance, this);
        }

        public static CallATraderState getInstance()
        {
            return Current.Game?.GetComponent<CallATraderState>() ?? Volatile.Read(ref instance);
        }

        public override void ExposeData()
        {
            lock (syncLock)
            {
                Scribe_Values.Look(ref _traderRequestActionDisabledUntil, "traderRequestActionDisabledUntil");
            }
        }

    }
}
