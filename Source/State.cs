using System.Threading;
using Verse;

namespace Arakos.CallATrader
{
    /// <summary>
    /// Per-savegame component storing the Orbital Traders Hub request cooldown state.
    /// </summary>
    /// <remarks>
    /// All state reads and mutations are thread-safe. Active game lookup is cached in an immutable
    /// <see cref="GameStateBinding"/> so repeated UI queries resolve in O(1) time rather than scanning
    /// <c>Game.components</c> every frame.
    /// </remarks>
    public class CallATraderState : GameComponent
    {
        private sealed class GameStateBinding
        {
            public readonly Game Game;
            public readonly CallATraderState State;

            public GameStateBinding(Game game, CallATraderState state)
            {
                Game = game;
                State = state;
            }
        }

        private static GameStateBinding currentBinding;
        private readonly Lock syncLock = new Lock();

        private int _traderRequestActionDisabledUntil;

        /// <summary>
        /// Gets or sets the absolute game tick until which calling the Orbital Traders Hub is disabled.
        /// </summary>
        /// <remarks>
        /// Reading this property clamps the stored tick against the currently configured maximum cooldown
        /// duration so lowering the cooldown setting immediately shortens an active cooldown.
        /// </remarks>
        public int traderRequestActionDisabledUntil
        {
            get
            {
                TickManager tickManager = Find.TickManager;
                if (tickManager == null)
                {
                    lock (syncLock)
                    {
                        return _traderRequestActionDisabledUntil;
                    }
                }

                return GetClampedDisabledUntil(tickManager.TicksAbs);
            }
            set
            {
                lock (syncLock)
                {
                    _traderRequestActionDisabledUntil = value;
                }
            }
        }

        /// <summary>
        /// Initializes a new <see cref="CallATraderState"/> for the specified <paramref name="game"/>.
        /// </summary>
        /// <param name="game">The owning RimWorld <see cref="Game"/> instance.</param>
        public CallATraderState(Game game)
        {
            Volatile.Write(ref currentBinding, new GameStateBinding(game, this));
        }

        /// <summary>
        /// Returns the <see cref="CallATraderState"/> associated with the active <see cref="Current.Game"/>
        /// in O(1) amortized time, falling back to the last constructed instance if no active game exists.
        /// </summary>
        /// <returns>The active <see cref="CallATraderState"/> instance, or <c>null</c> if none has been created.</returns>
        public static CallATraderState getInstance()
        {
            Game activeGame = Current.Game;
            GameStateBinding binding = Volatile.Read(ref currentBinding);

            if (activeGame == null)
            {
                return binding?.State;
            }

            if (binding != null && ReferenceEquals(binding.Game, activeGame))
            {
                return binding.State;
            }

            CallATraderState component = activeGame.GetComponent<CallATraderState>();
            if (component != null)
            {
                Volatile.Write(ref currentBinding, new GameStateBinding(activeGame, component));
                return component;
            }

            return binding?.State;
        }

        /// <summary>
        /// Returns the remaining cooldown duration in ticks at <paramref name="currentTicksAbs"/>.
        /// </summary>
        /// <param name="currentTicksAbs">Current absolute game tick.</param>
        /// <returns>Positive number of remaining cooldown ticks, or <c>0</c> if ready.</returns>
        internal int GetRemainingCooldownTicks(int currentTicksAbs)
        {
            int clampedDisabledUntil = GetClampedDisabledUntil(currentTicksAbs);
            int remaining = clampedDisabledUntil - currentTicksAbs;
            return remaining > 0 ? remaining : 0;
        }

        /// <summary>
        /// Returns whether calling the Orbital Traders Hub is currently on cooldown at <paramref name="currentTicksAbs"/>.
        /// </summary>
        /// <param name="currentTicksAbs">Current absolute game tick.</param>
        /// <returns><c>true</c> if still on cooldown; otherwise <c>false</c>.</returns>
        internal bool IsOnCooldown(int currentTicksAbs)
        {
            return GetRemainingCooldownTicks(currentTicksAbs) > 0;
        }

        /// <summary>
        /// Sets the cooldown expiration tick relative to <paramref name="currentTicksAbs"/> using overflow-safe arithmetic.
        /// </summary>
        /// <param name="currentTicksAbs">Current absolute game tick.</param>
        /// <param name="cooldownTicks">Cooldown duration in ticks.</param>
        internal void SetCooldownFrom(int currentTicksAbs, int cooldownTicks)
        {
            long targetTick = (long)currentTicksAbs + (cooldownTicks > 0 ? cooldownTicks : 0);
            int clampedTarget = targetTick >= int.MaxValue ? int.MaxValue : (int)targetTick;
            lock (syncLock)
            {
                _traderRequestActionDisabledUntil = clampedTarget;
            }
        }

        /// <summary>
        /// Serializes and deserializes the cooldown state via RimWorld's Scribe system.
        /// </summary>
        public override void ExposeData()
        {
            lock (syncLock)
            {
                Scribe_Values.Look(ref _traderRequestActionDisabledUntil, "traderRequestActionDisabledUntil");
            }
        }

        private int GetClampedDisabledUntil(int currentTicksAbs)
        {
            // Read settings snapshot before acquiring syncLock to avoid nested lock ordering.
            int maxCooldownDays = CallATrader.settings.GetSnapshot().CooldownRange.max;
            lock (syncLock)
            {
                _traderRequestActionDisabledUntil = TraderOfferUtility.ClampCooldownTick(
                    _traderRequestActionDisabledUntil,
                    currentTicksAbs,
                    maxCooldownDays);
                return _traderRequestActionDisabledUntil;
            }
        }
    }
}
