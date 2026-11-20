using HarmonyLib;
using System.Threading;
using UnityEngine;
using Verse;

namespace Arakos.CallATrader
{
    /// <summary>
    /// Entry point for the Call A Trader RimWorld mod. Manages mod settings access,
    /// Harmony patch registration, and optional third-party mod integrations.
    /// </summary>
    public class CallATrader : Mod
    {
        private static readonly Lock SettingsLock = new Lock();
        private static CallATrader instance;
        private static CallATraderSettings cachedSettings;

        /// <summary>
        /// Gets the active <see cref="CallATraderSettings"/> instance in a thread-safe manner.
        /// </summary>
        /// <remarks>
        /// Uses lock-free <see cref="Volatile.Read{T}(ref readonly T)"/> on the hot path and lazily
        /// initializes a fallback settings instance when invoked outside a full RimWorld mod load (e.g., in tests).
        /// </remarks>
        public static CallATraderSettings settings
        {
            get
            {
                CallATraderSettings current = Volatile.Read(ref cachedSettings);
                if (current != null)
                {
                    return current;
                }

                lock (SettingsLock)
                {
                    current = cachedSettings;
                    if (current != null)
                    {
                        return current;
                    }

                    CallATrader modInstance = Volatile.Read(ref instance);
                    current = modInstance != null
                        ? modInstance.GetSettings<CallATraderSettings>()
                        : new CallATraderSettings();
                    Volatile.Write(ref cachedSettings, current);
                    return current;
                }
            }
        }

        /// <summary>
        /// Gets the active per-savegame <see cref="CallATraderState"/> instance.
        /// </summary>
        public static CallATraderState state => CallATraderState.getInstance();

        /// <summary>
        /// Initializes the mod, loads settings, and applies Harmony patches.
        /// </summary>
        /// <param name="pack">Content pack metadata supplied by RimWorld.</param>
        public CallATrader(ModContentPack pack) : base(pack)
        {
            lock (SettingsLock)
            {
                Volatile.Write(ref instance, this);
                Volatile.Write(ref cachedSettings, GetSettings<CallATraderSettings>());
            }

            Harmony harmony = new Harmony(Constants.HARMONY_ID);
            // Register patch classes explicitly instead of scanning the entire assembly via reflection.
            harmony.CreateClassProcessor(typeof(Building_CommsConsole_Patch)).Patch();
            TraderShips_Patch.TryPatch(harmony);
        }

        /// <summary>
        /// Draws the mod settings window contents.
        /// </summary>
        /// <param name="inRect">Available UI rectangle for the settings window.</param>
        public override void DoSettingsWindowContents(Rect inRect)
        {
            settings.DoSettingsWindowContents(inRect);
            base.DoSettingsWindowContents(inRect);
        }

        /// <summary>
        /// Returns the localized category title displayed in RimWorld's mod settings list.
        /// </summary>
        /// <returns>The localized mod name.</returns>
        public override string SettingsCategory()
        {
            return Constants.MODNAME.Translate();
        }
    }
}
