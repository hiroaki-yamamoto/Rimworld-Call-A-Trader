using HarmonyLib;
using RimWorld;
using System.Reflection;
using System.Threading;
using UnityEngine;
using Verse;

namespace Arakos.CallATrader
{

    public class CallATrader : Mod
    {

        private static CallATrader instance;
        private static readonly Lock settingsLock = new Lock();
        private static CallATraderSettings fallbackSettings;

        public static CallATraderSettings settings
        {
            get
            {
                CallATrader modInstance = Volatile.Read(ref instance);
                if (modInstance != null)
                {
                    lock (settingsLock)
                    {
                        return modInstance.GetSettings<CallATraderSettings>();
                    }
                }
                lock (settingsLock)
                {
                    return fallbackSettings ?? (fallbackSettings = new CallATraderSettings());
                }
            }
            private set { }
        }
        public static CallATraderState state
        {
            get { return CallATraderState.getInstance(); }
            private set { }
        }

        public CallATrader(ModContentPack pack) : base(pack)
        {
            Volatile.Write(ref instance, this);
            Harmony harmony = new HarmonyLib.Harmony("arakos.callatrader.acat.callatrader");
            harmony.PatchAll(Assembly.GetExecutingAssembly());
            TraderShips_Patch.TryPatch(harmony);
        }

        public override void DoSettingsWindowContents(Rect inRect)
        {
            settings.DoSettingsWindowContents(inRect);
            base.DoSettingsWindowContents(inRect);
        }

        public override string SettingsCategory()
        {
            return Constants.MODNAME.Translate();
        }

    }

}