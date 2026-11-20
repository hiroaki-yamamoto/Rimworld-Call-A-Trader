using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Xml.Linq;
using Arakos.CallATrader;
using RimWorld;
using Verse;
using Xunit;

namespace CallATrader.Tests
{
    public class CallATraderTests
    {
        private sealed class FakeCompShip : ThingComp
        {
            public Map LastMap { get; private set; }
            public TraderKindDef LastTraderKind { get; private set; }

            public void GenerateInternalTradeShip(Map map, TraderKindDef traderKind)
            {
                LastMap = map;
                LastTraderKind = traderKind;
            }
        }

        private static class FakeIncidentWorkerTraderShip
        {
            public static Map LastLandedMap { get; set; }
            public static ThingWithComps LastLandedShip { get; set; }

            public static void LandShip(Map map, ThingWithComps ship)
            {
                LastLandedMap = map;
                LastLandedShip = ship;
            }
        }

        private static string GetModRoot()
        {
            DirectoryInfo dir = new DirectoryInfo(Path.GetDirectoryName(typeof(CallATraderTests).Assembly.Location)!);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "LoadFolders.xml")))
            {
                dir = dir.Parent;
            }

            Assert.NotNull(dir);
            return dir!.FullName;
        }

        [Fact]
        public void CreateArrivalIncident_SetsForcedAndRetryDurationAndTraderKind()
        {
            IncidentDef orbitalDef = new IncidentDef { defName = "OrbitalTraderArrival" };
            Map fakeMap = (Map)RuntimeHelpers.GetUninitializedObject(typeof(Map));
            TraderKindDef traderKind = new TraderKindDef { defName = "Orbital_BulkGoods", orbital = true };

            int currentTicks = 50000;
            int delayTicks = 120000;

            QueuedIncident queued = ChoiceLetter_SelectTrader.CreateArrivalIncident(
                orbitalDef,
                fakeMap,
                traderKind,
                currentTicks,
                delayTicks);

            Assert.NotNull(queued);
            Assert.Equal(currentTicks + delayTicks, queued.FireTick);
            Assert.Equal(GenDate.TicksPerDay * 2, queued.RetryDurationTicks);
            Assert.Same(orbitalDef, queued.FiringIncident.def);
            Assert.Same(fakeMap, queued.FiringIncident.parms.target);
            Assert.Same(traderKind, queued.FiringIncident.parms.traderKind);
            Assert.True(queued.FiringIncident.parms.forced);
        }

        [Fact]
        public void CreateOfferIncident_SetsForcedAndRetryDuration()
        {
            IncidentDef offerDef = new IncidentDef { defName = Constants.INCIDENT_DEF_NAME };
            Map fakeMap = (Map)RuntimeHelpers.GetUninitializedObject(typeof(Map));

            int currentTicks = 10000;
            int delayTicks = 2500;

            QueuedIncident queued = JobDriver_CallATrader.CreateOfferIncident(
                offerDef,
                fakeMap,
                currentTicks,
                delayTicks);

            Assert.NotNull(queued);
            Assert.Equal(currentTicks + delayTicks, queued.FireTick);
            Assert.Equal(GenDate.TicksPerDay * 2, queued.RetryDurationTicks);
            Assert.Same(offerDef, queued.FiringIncident.def);
            Assert.Same(fakeMap, queued.FiringIncident.parms.target);
            Assert.True(queued.FiringIncident.parms.forced);
        }

        [Fact]
        public void GetCommTargetsPatch_AppendsOrbitalTradersHubForNullAndNonNull()
        {
            IEnumerable<ICommunicable> fromNull = null;
            Building_CommsConsole_Patch.GetCommTargetsPatch(null, ref fromNull);
            List<ICommunicable> nullList = fromNull.ToList();
            Assert.Single(nullList);
            Assert.IsType<ICommunicable_OrbitalTradersHub>(nullList[0]);

            ICommunicable existingTarget = new ICommunicable_OrbitalTradersHub();
            IEnumerable<ICommunicable> existing = new[] { existingTarget };
            Building_CommsConsole_Patch.GetCommTargetsPatch(null, ref existing);
            List<ICommunicable> populatedList = existing.ToList();
            Assert.Equal(2, populatedList.Count);
            Assert.Same(existingTarget, populatedList[0]);
            Assert.IsType<ICommunicable_OrbitalTradersHub>(populatedList[1]);
        }

        [Fact]
        public async Task SettingsAccessor_IsThreadSafeWithoutModInstance()
        {
            Task<CallATraderSettings>[] tasks = Enumerable.Range(0, 16)
                .Select(_ => Task.Run(() => Arakos.CallATrader.CallATrader.settings))
                .ToArray();

            CallATraderSettings[] results = await Task.WhenAll(tasks);
            Assert.All(results, s => Assert.NotNull(s));
            Assert.Single(results.Distinct());
        }

        [Fact]
        public async Task SettingsSnapshot_ReturnsConsistentValuesUnderConcurrentReads()
        {
            CallATraderSettings settings = new CallATraderSettings
            {
                absolutCostRange = new IntRange(300, 900),
                relativeCostRange = new FloatRange(1.25f, 3.5f),
                delayRange = new IntRange(1, 4),
                cooldownRange = new IntRange(5, 15),
                timoutRange = new IntRange(8, 24),
                timeoutActive = false,
                canSelectTraderType = false,
                randomEventAllowed = false,
                considerColonyWealth = true
            };

            Task<CallATraderSettingsSnapshot>[] tasks = Enumerable.Range(0, 32)
                .Select(_ => Task.Run(() => settings.GetSnapshot()))
                .ToArray();

            CallATraderSettingsSnapshot[] snapshots = await Task.WhenAll(tasks);
            Assert.All(snapshots, snap =>
            {
                Assert.Equal(new IntRange(300, 900), snap.AbsoluteCostRange);
                Assert.Equal(new FloatRange(1.25f, 3.5f), snap.RelativeCostRange);
                Assert.Equal(new IntRange(1, 4), snap.DelayRange);
                Assert.Equal(new IntRange(5, 15), snap.CooldownRange);
                Assert.Equal(new IntRange(8, 24), snap.TimeoutRange);
                Assert.False(snap.TimeoutActive);
                Assert.False(snap.CanSelectTraderType);
                Assert.False(snap.RandomEventAllowed);
                Assert.True(snap.ConsiderColonyWealth);
            });
        }

        [Fact]
        public void CostRangeParser_ParseAbsoluteRange_HandlesValidNegativeFallbackAndOrdering()
        {
            string min = "500";
            string max = "1000";
            IntRange parsed = CostRangeParser.ParseAbsoluteRange(ref min, ref max, new IntRange(400, 800), false);
            Assert.Equal(new IntRange(500, 1000), parsed);

            // Clamps negative min and max to 0
            min = "-50";
            max = "-10";
            parsed = CostRangeParser.ParseAbsoluteRange(ref min, ref max, new IntRange(400, 800), false);
            Assert.Equal(new IntRange(0, 0), parsed);
            Assert.Equal("0", min);
            Assert.Equal("0", max);

            // When min > max and min changed, max follows min
            min = "900";
            max = "400";
            parsed = CostRangeParser.ParseAbsoluteRange(ref min, ref max, new IntRange(100, 200), minInputChanged: true);
            Assert.Equal(new IntRange(900, 900), parsed);
            Assert.Equal("900", max);

            // When min > max and max changed, min follows max
            min = "900";
            max = "400";
            parsed = CostRangeParser.ParseAbsoluteRange(ref min, ref max, new IntRange(100, 200), minInputChanged: false);
            Assert.Equal(new IntRange(400, 400), parsed);
            Assert.Equal("400", min);

            // Invalid input falls back to existing values
            min = "abc";
            max = "xyz";
            parsed = CostRangeParser.ParseAbsoluteRange(ref min, ref max, new IntRange(400, 800), false);
            Assert.Equal(new IntRange(400, 800), parsed);
        }

        [Fact]
        public void CostRangeParser_ParseRelativeRange_HandlesDecimalsNonFiniteAndOrdering()
        {
            string min = "0.75";
            string max = "2.5";
            FloatRange parsed = CostRangeParser.ParseRelativeRange(ref min, ref max, new FloatRange(0.5f, 2f), false);
            Assert.Equal(0.75f, parsed.min);
            Assert.Equal(2.5f, parsed.max);

            // Rejects NaN and Infinity and falls back
            min = "NaN";
            max = "Infinity";
            parsed = CostRangeParser.ParseRelativeRange(ref min, ref max, new FloatRange(0.5f, 2f), false);
            Assert.Equal(0.5f, parsed.min);
            Assert.Equal(2f, parsed.max);

            // Clamps negative values
            min = "-1.5";
            max = "2.0";
            parsed = CostRangeParser.ParseRelativeRange(ref min, ref max, new FloatRange(0.5f, 2f), true);
            Assert.Equal(0f, parsed.min);
            Assert.Equal(2f, parsed.max);
            Assert.Equal("0", min);

            // Enforces min <= max
            min = "3.5";
            max = "1.5";
            parsed = CostRangeParser.ParseRelativeRange(ref min, ref max, new FloatRange(0.5f, 2f), minInputChanged: true);
            Assert.Equal(3.5f, parsed.min);
            Assert.Equal(3.5f, parsed.max);
            Assert.Equal("3.5", max);
        }

        [Fact]
        public void TraderOfferUtility_CalculateFee_SupportsAbsoluteAndRelativeModes()
        {
            CallATraderSettingsSnapshot absoluteSettings = new CallATraderSettingsSnapshot(
                new IntRange(400, 800),
                new FloatRange(0.5f, 2f),
                new IntRange(2, 5),
                new IntRange(10, 30),
                new IntRange(12, 42),
                true,
                true,
                true,
                considerColonyWealth: false);

            Assert.Equal(470, TraderOfferUtility.CalculateFee(in absoluteSettings, 100000f, 1f, 479));
            Assert.Equal(0, TraderOfferUtility.CalculateFee(in absoluteSettings, 100000f, 1f, -50));

            CallATraderSettingsSnapshot relativeSettings = new CallATraderSettingsSnapshot(
                new IntRange(400, 800),
                new FloatRange(0.5f, 2f),
                new IntRange(2, 5),
                new IntRange(10, 30),
                new IntRange(12, 42),
                true,
                true,
                true,
                considerColonyWealth: true);

            Assert.Equal(1500, TraderOfferUtility.CalculateFee(in relativeSettings, 100000f, 1.5f, 479));
            Assert.Equal(0, TraderOfferUtility.CalculateFee(in relativeSettings, -5000f, 1.5f, 479));
            Assert.Equal(0, TraderOfferUtility.CalculateFee(in relativeSettings, float.NaN, 1.5f, 479));
        }

        [Fact]
        public void TraderOfferUtility_CountLaunchableSilver_CountsOnlySilverStacks()
        {
            ThingDef silverDef = (ThingDef)RuntimeHelpers.GetUninitializedObject(typeof(ThingDef));
            silverDef.defName = "Silver";
            ThingDef steelDef = (ThingDef)RuntimeHelpers.GetUninitializedObject(typeof(ThingDef));
            steelDef.defName = "Steel";

            Thing silverStack1 = (Thing)RuntimeHelpers.GetUninitializedObject(typeof(Thing));
            silverStack1.def = silverDef;
            silverStack1.stackCount = 350;

            Thing steelStack = (Thing)RuntimeHelpers.GetUninitializedObject(typeof(Thing));
            steelStack.def = steelDef;
            steelStack.stackCount = 500;

            Thing silverStack2 = (Thing)RuntimeHelpers.GetUninitializedObject(typeof(Thing));
            silverStack2.def = silverDef;
            silverStack2.stackCount = 250;

            int count = TraderOfferUtility.CountLaunchableSilver(
                new Thing[] { silverStack1, null, steelStack, silverStack2 },
                silverDef);

            Assert.Equal(600, count);
            Assert.Equal(0, TraderOfferUtility.CountLaunchableSilver((IEnumerable<Thing>)null, silverDef));
            Assert.Equal(0, TraderOfferUtility.CountLaunchableSilver(Array.Empty<Thing>(), silverDef));
        }

        [Fact]
        public void TraderOfferUtility_OrbitalFilterAndOfferValidation_WorkAccurately()
        {
            TraderKindDef orbitalDef = new TraderKindDef { defName = "Orbital_Bulk", orbital = true };
            TraderKindDef caravanDef = new TraderKindDef { defName = "Caravan_Bulk", orbital = false };
            List<TraderKindDef> allDefs = new List<TraderKindDef> { caravanDef, null, orbitalDef };

            List<TraderKindDef> filtered = TraderOfferUtility.GetOrbitalTraderDefs(allDefs);
            Assert.Single(filtered);
            Assert.Same(orbitalDef, filtered[0]);
            Assert.True(TraderOfferUtility.HasOrbitalTrader(allDefs));
            Assert.False(TraderOfferUtility.HasOrbitalTrader(new List<TraderKindDef> { caravanDef }));

            // Null map -> NoOrbitalTradersAvailable
            Assert.Equal(
                OfferValidationStatus.NoOrbitalTradersAvailable,
                TraderOfferUtility.ValidateOfferConditions(null, allDefs, IncidentWorker_OrbitalTraderVisitingOffer.MaxPassingShips));

            // Map with passingShipManager below limit -> Valid
            Map map = (Map)RuntimeHelpers.GetUninitializedObject(typeof(Map));
            PassingShipManager shipManager = new PassingShipManager(map);
            map.passingShipManager = shipManager;

            Assert.Equal(
                OfferValidationStatus.Valid,
                TraderOfferUtility.ValidateOfferConditions(map, allDefs, IncidentWorker_OrbitalTraderVisitingOffer.MaxPassingShips));

            // Map with no orbital traders -> NoOrbitalTradersAvailable
            Assert.Equal(
                OfferValidationStatus.NoOrbitalTradersAvailable,
                TraderOfferUtility.ValidateOfferConditions(map, new List<TraderKindDef> { caravanDef }, IncidentWorker_OrbitalTraderVisitingOffer.MaxPassingShips));

            // Map at passing ship limit -> TooManyTraders
            for (int i = 0; i < IncidentWorker_OrbitalTraderVisitingOffer.MaxPassingShips; i++)
            {
                shipManager.passingShips.Add((PassingShip)RuntimeHelpers.GetUninitializedObject(typeof(PassingShip)));
            }

            Assert.Equal(
                OfferValidationStatus.TooManyTraders,
                TraderOfferUtility.ValidateOfferConditions(map, allDefs, IncidentWorker_OrbitalTraderVisitingOffer.MaxPassingShips));
        }

        [Fact]
        public void TraderOfferUtility_ClampCooldownTick_ClampsAndPreventsOverflow()
        {
            int currentTick = 100000;
            int maxDays = 10;
            int expectedMax = currentTick + (maxDays * GenDate.TicksPerDay);

            Assert.Equal(currentTick + 5000, TraderOfferUtility.ClampCooldownTick(currentTick + 5000, currentTick, maxDays));
            Assert.Equal(expectedMax, TraderOfferUtility.ClampCooldownTick(expectedMax + 50000, currentTick, maxDays));
            Assert.Equal(int.MaxValue, TraderOfferUtility.ClampCooldownTick(int.MaxValue, int.MaxValue - 100, 60));
        }

        [Fact]
        public async Task CallATraderState_CooldownOperations_AreThreadSafe()
        {
            Game fakeGame = (Game)RuntimeHelpers.GetUninitializedObject(typeof(Game));
            CallATraderState state = new CallATraderState(fakeGame);

            int baseTick = 200000;
            int cooldownTicks = 2 * GenDate.TicksPerDay;
            state.SetCooldownFrom(baseTick, cooldownTicks);

            Assert.True(state.IsOnCooldown(baseTick + 1000));
            Assert.Equal(cooldownTicks - 1000, state.GetRemainingCooldownTicks(baseTick + 1000));
            Assert.False(state.IsOnCooldown(baseTick + cooldownTicks));
            Assert.Equal(0, state.GetRemainingCooldownTicks(baseTick + cooldownTicks));

            Task[] tasks = Enumerable.Range(0, 16)
                .Select(i => Task.Run(() =>
                {
                    state.SetCooldownFrom(baseTick, (i + 1) * GenDate.TicksPerHour);
                    int remaining = state.GetRemainingCooldownTicks(baseTick);
                    Assert.True(remaining >= 0);
                }))
                .ToArray();

            await Task.WhenAll(tasks);
        }

        [Fact]
        public void TraderShipsPatch_CompiledBridge_ExecutesDelegatesWithoutReflectionInvoke()
        {
            FakeIncidentWorkerTraderShip.LastLandedMap = null;
            FakeIncidentWorkerTraderShip.LastLandedShip = null;

            TraderShips_Patch.TraderShipsBridge bridge = TraderShips_Patch.BuildBridge(
                typeof(FakeCompShip),
                typeof(FakeIncidentWorkerTraderShip));

            ThingDef shipDef = (ThingDef)RuntimeHelpers.GetUninitializedObject(typeof(ThingDef));
            shipDef.defName = "FakeTraderShipDef";
            shipDef.comps = new List<CompProperties>
            {
                new CompProperties { compClass = typeof(FakeCompShip) }
            };
            ThingWithComps ship = (ThingWithComps)RuntimeHelpers.GetUninitializedObject(typeof(ThingWithComps));
            ship.def = shipDef;
            ship.InitializeComps();

            Map fakeMap = (Map)RuntimeHelpers.GetUninitializedObject(typeof(Map));
            TraderKindDef traderKind = new TraderKindDef { defName = "Orbital_Exotic", orbital = true };

            bool executed = TraderShips_Patch.TryExecuteBridge(bridge, fakeMap, traderKind, ship);

            Assert.True(executed);
            FakeCompShip comp = Assert.IsType<FakeCompShip>(TraderShips_Patch.FindCompByType(ship.AllComps, typeof(FakeCompShip)));
            Assert.Same(fakeMap, comp.LastMap);
            Assert.Same(traderKind, comp.LastTraderKind);
            Assert.Same(fakeMap, FakeIncidentWorkerTraderShip.LastLandedMap);
            Assert.Same(ship, FakeIncidentWorkerTraderShip.LastLandedShip);
        }

        [Fact]
        public void ModMetadataAndLoadFolders_SupportRimWorld17()
        {
            string modRoot = GetModRoot();

            XDocument aboutDoc = XDocument.Load(Path.Combine(modRoot, "About", "About.xml"));
            List<string> versions = aboutDoc.Root!
                .Element("supportedVersions")!
                .Elements("li")
                .Select(e => e.Value.Trim())
                .ToList();
            Assert.Contains("1.7", versions);

            XDocument loadFoldersDoc = XDocument.Load(Path.Combine(modRoot, "LoadFolders.xml"));
            XElement v17 = loadFoldersDoc.Root!.Element("v1.7");
            Assert.NotNull(v17);

            List<string> folders = v17!.Elements("li").Select(e => e.Value.Trim()).ToList();
            Assert.Contains("/", folders);
            Assert.Contains("1.7", folders);
            Assert.True(File.Exists(Path.Combine(modRoot, "1.7", "Assemblies", "CallATrader.dll")));

            XDocument incidentDoc = XDocument.Load(Path.Combine(modRoot, "Defs", "Storyteller", "Incidents_TraderOffer.xml"));
            XElement offerIncident = incidentDoc.Root!.Element("IncidentDef");
            Assert.NotNull(offerIncident);
            Assert.Equal("true", offerIncident!.Element("canOccurOnAllPlanetLayers")?.Value);
        }

        [Fact]
        public void HarmonyPatch_PatchesBuildingCommsConsoleGetCommTargets()
        {
            var harmony = new HarmonyLib.Harmony("arakos.callatrader.acat.test");
            var patched = harmony.CreateClassProcessor(typeof(Building_CommsConsole_Patch)).Patch();
            Assert.NotEmpty(patched);
            harmony.UnpatchAll("arakos.callatrader.acat.test");
        }
    }
}
