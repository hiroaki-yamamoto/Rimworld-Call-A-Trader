using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Reflection;
using System.Threading;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Arakos.CallATrader
{
    /// <summary>
    /// Optional runtime integration patch for AUTOMATIC's Trader Ships mod so requested orbital trader kinds
    /// are preserved when Trader Ships intercepts orbital trader arrivals.
    /// </summary>
    /// <remarks>
    /// Because Trader Ships is an optional third-party mod without a compile-time assembly reference,
    /// its types and methods are discovered once at startup and compiled into strongly-typed delegates
    /// via <see cref="Expression"/> trees. Runtime execution uses compiled delegates with zero
    /// <see cref="MethodBase.Invoke(object, object[])"/> reflection overhead.
    /// </remarks>
    public static class TraderShips_Patch
    {
        private const string TraderShipsAssemblyName = "TraderShips";
        private const string CompShipTypeName = "TraderShips.CompShip";
        private const string IncidentWorkerTypeName = "TraderShips.IncidentWorkerTraderShip";
        private const string GenerateTradeShipMethodName = "GenerateInternalTradeShip";
        private const string LandShipMethodName = "LandShip";
        private const string TryExecuteWorkerMethodName = "TryExecuteWorker";
        private const string ShipThingDefName = "TraderShipsShip";

        internal sealed class TraderShipsBridge
        {
            public Type CompShipType { get; }
            public Action<ThingComp, Map, TraderKindDef> GenerateInternalTradeShip { get; }
            public Action<Map, ThingWithComps> LandShip { get; }

            public TraderShipsBridge(
                Type compShipType,
                Action<ThingComp, Map, TraderKindDef> generateInternalTradeShip,
                Action<Map, ThingWithComps> landShip)
            {
                CompShipType = compShipType;
                GenerateInternalTradeShip = generateInternalTradeShip;
                LandShip = landShip;
            }
        }

        private static readonly Lock PatchLock = new Lock();
        private static TraderShipsBridge activeBridge;

        /// <summary>
        /// Detects whether the optional Trader Ships mod is loaded and patches its incident worker once in a thread-safe manner.
        /// </summary>
        /// <param name="harmony">Harmony instance used to register the compatibility prefix patch.</param>
        public static void TryPatch(Harmony harmony)
        {
            if (harmony == null || Volatile.Read(ref activeBridge) != null)
            {
                return;
            }

            lock (PatchLock)
            {
                if (activeBridge != null)
                {
                    return;
                }

                if (!TryFindTraderShipsAssembly(out ModContentPack modTraderShips, out Assembly assemblyTraderShips))
                {
                    return;
                }

                try
                {
                    Type compShipType = assemblyTraderShips.GetType(CompShipTypeName, throwOnError: true);
                    Type incidentWorkerType = assemblyTraderShips.GetType(IncidentWorkerTypeName, throwOnError: true);

                    MethodInfo tryExecuteWorkerMethod = incidentWorkerType.GetMethod(
                        TryExecuteWorkerMethodName,
                        BindingFlags.Instance | BindingFlags.NonPublic,
                        Type.DefaultBinder,
                        new[] { typeof(IncidentParms) },
                        null)
                        ?? throw new MissingMethodException(IncidentWorkerTypeName, TryExecuteWorkerMethodName);

                    TraderShipsBridge bridge = BuildBridge(compShipType, incidentWorkerType);
                    Volatile.Write(ref activeBridge, bridge);

                    harmony.Patch(
                        tryExecuteWorkerMethod,
                        prefix: new HarmonyMethod(typeof(TraderShips_Patch), nameof(TryExecuteWorker_Patch)));

                    Log.Message($"Call A Trader successfully patched {modTraderShips.Name}.");
                }
                catch (Exception ex)
                {
                    Volatile.Write(ref activeBridge, null);
                    Log.Warning(
                        $"Mod Call A Trader detected but failed to integrate with Mod {modTraderShips.Name}. " +
                        $"Method patch was not applied, hence TraderShips will not necessarily fit the requested trader type. Reason: {ex}");
                }
            }
        }

        /// <summary>
        /// Harmony prefix for <c>TraderShips.IncidentWorkerTraderShip.TryExecuteWorker</c> that spawns a landed
        /// trade ship using the player's requested <see cref="IncidentParms.traderKind"/>.
        /// </summary>
        /// <param name="__result">Set to <c>true</c> when the patched execution succeeds.</param>
        /// <param name="parms">Incident parameters containing the target map and requested trader kind.</param>
        /// <returns><c>false</c> to skip the original method on success; <c>true</c> to fall back to the original method on failure.</returns>
        public static bool TryExecuteWorker_Patch(ref bool __result, IncidentParms parms)
        {
            TraderShipsBridge bridge = Volatile.Read(ref activeBridge);
            if (bridge == null || parms?.target is not Map map)
            {
                return true;
            }

            try
            {
                ThingDef shipDef = DefDatabase<ThingDef>.GetNamed(ShipThingDefName, errorOnFail: false);
                if (shipDef == null || ThingMaker.MakeThing(shipDef) is not ThingWithComps ship)
                {
                    return true;
                }

                if (!TryExecuteBridge(bridge, map, parms.traderKind, ship))
                {
                    return true;
                }

                Log.Message("Successfully executed patched 'TraderShips.IncidentWorkerTraderShip.TryExecuteWorker(..)' method");
                __result = true;
                return false;
            }
            catch (Exception ex)
            {
                Log.Error("Failed to invoke patched 'TraderShips.IncidentWorkerTraderShip.TryExecuteWorker(..)' method! Invoking original method instead. " + ex);
                return true;
            }
        }

        /// <summary>
        /// Compiles strongly-typed delegates for Trader Ships methods from discovered types.
        /// </summary>
        /// <param name="compShipType">Discovered <c>TraderShips.CompShip</c> type.</param>
        /// <param name="incidentWorkerType">Discovered <c>TraderShips.IncidentWorkerTraderShip</c> type.</param>
        /// <returns>An immutable <see cref="TraderShipsBridge"/> containing compiled delegates.</returns>
        /// <exception cref="MissingMethodException">Thrown when a required integration method cannot be found.</exception>
        internal static TraderShipsBridge BuildBridge(Type compShipType, Type incidentWorkerType)
        {
            MethodInfo generateMethod = compShipType.GetMethod(
                GenerateTradeShipMethodName,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                null,
                new[] { typeof(Map), typeof(TraderKindDef) },
                null)
                ?? compShipType.GetMethod(GenerateTradeShipMethodName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                ?? throw new MissingMethodException(compShipType.FullName, GenerateTradeShipMethodName);

            MethodInfo landShipMethod = incidentWorkerType.GetMethod(
                LandShipMethodName,
                BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
                ?? throw new MissingMethodException(incidentWorkerType.FullName, LandShipMethodName);

            Action<ThingComp, Map, TraderKindDef> generateDelegate = CompileGenerateTradeShipDelegate(compShipType, generateMethod);
            Action<Map, ThingWithComps> landShipDelegate = CompileLandShipDelegate(landShipMethod);

            return new TraderShipsBridge(compShipType, generateDelegate, landShipDelegate);
        }

        /// <summary>
        /// Executes the compiled Trader Ships integration delegates against an existing ship instance.
        /// </summary>
        /// <param name="bridge">Compiled bridge delegates.</param>
        /// <param name="map">Target colony map.</param>
        /// <param name="traderKindDef">Requested orbital trader kind definition.</param>
        /// <param name="ship">Created ship <see cref="ThingWithComps"/> instance.</param>
        /// <returns><c>true</c> if the ship component was found and both delegates executed; otherwise <c>false</c>.</returns>
        internal static bool TryExecuteBridge(
            TraderShipsBridge bridge,
            Map map,
            TraderKindDef traderKindDef,
            ThingWithComps ship)
        {
            if (bridge == null || map == null || ship == null)
            {
                return false;
            }

            ThingComp comp = FindCompByType(ship.AllComps, bridge.CompShipType);
            if (comp == null)
            {
                return false;
            }

            bridge.GenerateInternalTradeShip(comp, map, traderKindDef);
            bridge.LandShip(map, ship);
            return true;
        }

        internal static ThingComp FindCompByType(IList<ThingComp> comps, Type targetType)
        {
            if (comps == null || targetType == null)
            {
                return null;
            }

            for (int i = 0; i < comps.Count; i++)
            {
                ThingComp comp = comps[i];
                if (comp != null && comp.GetType() == targetType)
                {
                    return comp;
                }
            }

            return null;
        }

        private static bool TryFindTraderShipsAssembly(out ModContentPack matchedMod, out Assembly matchedAssembly)
        {
            foreach (ModContentPack mod in LoadedModManager.RunningMods)
            {
                List<Assembly> loadedAssemblies = mod?.assemblies?.loadedAssemblies;
                if (loadedAssemblies == null)
                {
                    continue;
                }

                for (int i = 0; i < loadedAssemblies.Count; i++)
                {
                    Assembly assembly = loadedAssemblies[i];
                    if (string.Equals(assembly.GetName().Name, TraderShipsAssemblyName, StringComparison.Ordinal))
                    {
                        matchedMod = mod;
                        matchedAssembly = assembly;
                        return true;
                    }
                }
            }

            matchedMod = null;
            matchedAssembly = null;
            return false;
        }

        private static Action<ThingComp, Map, TraderKindDef> CompileGenerateTradeShipDelegate(
            Type compShipType,
            MethodInfo method)
        {
            ParameterInfo[] parameters = method.GetParameters();
            if (parameters.Length != 2)
            {
                throw new InvalidOperationException(
                    $"Expected 2 parameters on {compShipType.FullName}.{method.Name}, found {parameters.Length}.");
            }

            ParameterExpression compParam = Expression.Parameter(typeof(ThingComp), "comp");
            ParameterExpression mapParam = Expression.Parameter(typeof(Map), "map");
            ParameterExpression traderKindParam = Expression.Parameter(typeof(TraderKindDef), "traderKind");

            Expression instanceExpr = Expression.Convert(compParam, compShipType);
            Expression arg0 = ConvertIfNeeded(mapParam, parameters[0].ParameterType);
            Expression arg1 = ConvertIfNeeded(traderKindParam, parameters[1].ParameterType);

            MethodCallExpression callExpr = Expression.Call(instanceExpr, method, arg0, arg1);
            Expression body = method.ReturnType == typeof(void)
                ? (Expression)callExpr
                : Expression.Block(typeof(void), callExpr);

            return Expression.Lambda<Action<ThingComp, Map, TraderKindDef>>(
                body,
                compParam,
                mapParam,
                traderKindParam).Compile();
        }

        private static Action<Map, ThingWithComps> CompileLandShipDelegate(MethodInfo method)
        {
            ParameterInfo[] parameters = method.GetParameters();
            if (parameters.Length != 2)
            {
                throw new InvalidOperationException(
                    $"Expected 2 parameters on {method.DeclaringType?.FullName}.{method.Name}, found {parameters.Length}.");
            }

            ParameterExpression mapParam = Expression.Parameter(typeof(Map), "map");
            ParameterExpression shipParam = Expression.Parameter(typeof(ThingWithComps), "ship");

            Expression arg0 = ConvertIfNeeded(mapParam, parameters[0].ParameterType);
            Expression arg1 = ConvertIfNeeded(shipParam, parameters[1].ParameterType);

            MethodCallExpression callExpr = Expression.Call(method, arg0, arg1);
            Expression body = method.ReturnType == typeof(void)
                ? (Expression)callExpr
                : Expression.Block(typeof(void), callExpr);

            return Expression.Lambda<Action<Map, ThingWithComps>>(body, mapParam, shipParam).Compile();
        }

        private static Expression ConvertIfNeeded(Expression expression, Type targetType)
        {
            return expression.Type == targetType
                ? expression
                : Expression.Convert(expression, targetType);
        }
    }
}
