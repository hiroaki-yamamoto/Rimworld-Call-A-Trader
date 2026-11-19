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
            IncidentDefOf.OrbitalTraderArrival = orbitalDef;

            Map fakeMap = (Map)RuntimeHelpers.GetUninitializedObject(typeof(Map));
            TraderKindDef traderKind = new TraderKindDef { defName = "Orbital_BulkGoods", orbital = true };

            int currentTicks = 50000;
            int delayTicks = 120000;

            QueuedIncident queued = ChoiceLetter_SelectTrader.CreateArrivalIncident(fakeMap, traderKind, currentTicks, delayTicks);

            Assert.NotNull(queued);
            Assert.Equal(currentTicks + delayTicks, queued.FireTick);
            Assert.Equal(GenDate.TicksPerDay * 2, queued.RetryDurationTicks);
            Assert.Same(orbitalDef, queued.FiringIncident.def);
            Assert.Same(fakeMap, queued.FiringIncident.parms.target);
            Assert.Same(traderKind, queued.FiringIncident.parms.traderKind);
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

            IEnumerable<ICommunicable> existing = Array.Empty<ICommunicable>();
            Building_CommsConsole_Patch.GetCommTargetsPatch(null, ref existing);
            List<ICommunicable> populatedList = existing.ToList();
            Assert.Single(populatedList);
            Assert.IsType<ICommunicable_OrbitalTradersHub>(populatedList[0]);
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
