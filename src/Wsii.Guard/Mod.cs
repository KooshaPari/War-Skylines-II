using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Game;
using Game.Modding;
using HarmonyLib;

namespace WsiiGuard
{
    /// <summary>
    /// Narrow guard for the WSII 0.1.1.50 native crash.
    ///
    /// The crash is Unity.Entities.EntityManager:AddComponentData taking the structural-change path,
    /// reached from WarSkylinesII.GroundIntegration.GroundInvasionSystem.LoadDefenses and
    /// WarSkylinesII.Stats.WarStatisticsSystem.EnsureHistoryCity. A previous attempt that patched
    /// whole OnUpdate methods through a wildcard scan produced InvalidProgramException on unrelated
    /// systems, so this build patches exactly four named methods and nothing else.
    ///
    /// Two measured defects are handled here, both observed on 2026-12-01:
    ///  1. A separate mod can load before WarSkylinesII, so the target types do not exist yet and
    ///     patching silently covered only 2 of 4 methods. Resolution is therefore retried whenever
    ///     a new assembly loads in the domain.
    ///  2. Compiling against one 0Harmony and running against another raised
    ///     MissingMethodException on Harmony.Patch. The overload is selected at runtime instead.
    /// </summary>
    public sealed class Mod : IMod
    {
        private const string HarmonyId = "kooshapari.wsii.guard";

        private static readonly string[] TargetSpecs =
        {
            "WarSkylinesII.GroundIntegration.GroundInvasionSystem|OnUpdate",
            "WarSkylinesII.GroundIntegration.GroundInvasionSystem|LoadDefenses",
            "WarSkylinesII.Stats.WarStatisticsSystem|OnUpdate",
            "WarSkylinesII.Stats.WarStatisticsSystem|EnsureHistoryCity",
        };

        private static readonly object Sync = new object();
        private static readonly HashSet<string> Patched = new HashSet<string>(StringComparer.Ordinal);
        private static readonly List<string> Pending = new List<string>(TargetSpecs);

        private static Harmony _harmony;
        private static MethodInfo _patchMethod;
        private static String _logPath;
        private static bool _subscribed;

        public void OnLoad(UpdateSystem updateSystem)
        {
            Log("OnLoad enter");
            Log("runtime harmony: " + DescribeHarmony());

            string dir = ModDirectory();
            if (File.Exists(Path.Combine(dir, "disable_patch.flag")))
            {
                Log("disabled by disable_patch.flag; no patches applied");
                return;
            }

            try
            {
                _harmony = new Harmony(HarmonyId);
                _patchMethod = ResolvePatchMethod();
                if (_patchMethod == null)
                {
                    Log("no usable Harmony.Patch overload found");
                    return;
                }

                Log("using Harmony.Patch overload with " + _patchMethod.GetParameters().Length + " parameters");

                if (!_subscribed)
                {
                    AppDomain.CurrentDomain.AssemblyLoad += OnAssemblyLoad;
                    _subscribed = true;
                }

                TryInstallAll("initial");
            }
            catch (Exception ex)
            {
                Log("OnLoad-ERROR " + ex.GetType().Name + ": " + ex.Message);
            }

            Log("OnLoad exit");
        }

        public void OnDispose()
        {
            try
            {
                if (_subscribed)
                {
                    AppDomain.CurrentDomain.AssemblyLoad -= OnAssemblyLoad;
                    _subscribed = false;
                }

                if (_harmony != null)
                {
                    MethodInfo unpatchAll = typeof(Harmony)
                        .GetMethods(BindingFlags.Public | BindingFlags.Instance)
                        .FirstOrDefault(m => m.Name == "UnpatchAll"
                            && m.GetParameters().Length == 1
                            && m.GetParameters()[0].ParameterType == typeof(string));
                    if (unpatchAll != null)
                    {
                        unpatchAll.Invoke(_harmony, new object[] { HarmonyId });
                    }
                }
            }
            catch (Exception)
            {
            }

            Log("OnDispose");
        }

        private static void OnAssemblyLoad(object sender, AssemblyLoadEventArgs args)
        {
            try
            {
                string name = args.LoadedAssembly.GetName().Name;
                if (name != "WarSkylinesII" && name != "Game")
                {
                    return;
                }

                TryInstallAll("assembly-load:" + name);
            }
            catch (Exception ex)
            {
                Log("assembly-load-handler-error " + ex.GetType().Name + ": " + ex.Message);
            }
        }

        private static void TryInstallAll(string trigger)
        {
            lock (Sync)
            {
                if (_harmony == null || _patchMethod == null || Pending.Count == 0)
                {
                    return;
                }

                HarmonyMethod prefix = new HarmonyMethod(typeof(Mod).GetMethod(nameof(Skip), BindingFlags.Static | BindingFlags.Public));
                List<string> resolvedNow = new List<string>();

                foreach (string spec in Pending.ToArray())
                {
                    int split = spec.IndexOf('|');
                    string typeName = spec.Substring(0, split);
                    string methodName = spec.Substring(split + 1);

                    if (PatchOne(typeName, methodName, prefix))
                    {
                        resolvedNow.Add(spec);
                    }
                }

                foreach (string spec in resolvedNow)
                {
                    Pending.Remove(spec);
                }

                Log("trigger=" + trigger + " patched now=" + resolvedNow.Count + " remaining=" + Pending.Count
                    + " total=" + Patched.Count);

                if (Pending.Count == 0)
                {
                    Log("patched method count: " + Patched.Count);
                    if (_subscribed)
                    {
                        AppDomain.CurrentDomain.AssemblyLoad -= OnAssemblyLoad;
                        _subscribed = false;
                    }
                }
            }
        }

        /// <summary>Prefix that skips the original method entirely.</summary>
        public static bool Skip()
        {
            return false;
        }

        /// <summary>
        /// Lowest-arity Patch overload whose parameters after the target are all HarmonyMethod.
        /// Harmony 2.3 exposes Patch(MethodBase, prefix, postfix, transpiler, finalizer); later
        /// builds add ilmanipulator. Selecting at runtime keeps both working.
        /// </summary>
        private static MethodInfo ResolvePatchMethod()
        {
            return typeof(Harmony)
                .GetMethods(BindingFlags.Public | BindingFlags.Instance)
                .Where(m => m.Name == "Patch")
                .Where(m =>
                {
                    ParameterInfo[] p = m.GetParameters();
                    if (p.Length < 2 || p[0].ParameterType != typeof(MethodBase))
                    {
                        return false;
                    }

                    for (int i = 1; i < p.Length; i++)
                    {
                        if (p[i].ParameterType != typeof(HarmonyMethod))
                        {
                            return false;
                        }
                    }

                    return true;
                })
                .OrderBy(m => m.GetParameters().Length)
                .FirstOrDefault();
        }

        private static string DescribeHarmony()
        {
            try
            {
                Assembly asm = typeof(Harmony).Assembly;
                return asm.GetName().Name + " " + asm.GetName().Version;
            }
            catch (Exception ex)
            {
                return "unavailable: " + ex.GetType().Name;
            }
        }

        private static bool PatchOne(string typeName, string methodName, HarmonyMethod prefix)
        {
            string key = typeName + "." + methodName;
            if (Patched.Contains(key))
            {
                return false;
            }

            Type type = ResolveType(typeName);
            if (type == null)
            {
                Log("target type unresolved: " + typeName);
                return false;
            }

            MethodInfo target = type.GetMethod(methodName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (target == null)
            {
                Log("target method unresolved: " + key);
                return false;
            }

            try
            {
                ParameterInfo[] ps = _patchMethod.GetParameters();
                object[] args = new object[ps.Length];
                args[0] = target;
                args[1] = prefix;
                for (int i = 2; i < ps.Length; i++)
                {
                    args[i] = null;
                }

                _patchMethod.Invoke(_harmony, args);
                Patched.Add(key);
                Log("patched " + key);
                return true;
            }
            catch (Exception ex)
            {
                Exception inner = ex is TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex;
                Log("patch-failed " + key + " " + inner.GetType().Name + ": " + inner.Message);
                return false;
            }
        }

        private static Type ResolveType(string typeName)
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    Type t = asm.GetType(typeName, false);
                    if (t != null)
                    {
                        return t;
                    }
                }
                catch (Exception)
                {
                }
            }

            return null;
        }

        private static string ModDirectory()
        {
            string location = typeof(Mod).Assembly.Location;
            if (!string.IsNullOrEmpty(location))
            {
                string dir = Path.GetDirectoryName(location);
                if (!string.IsNullOrEmpty(dir) && File.Exists(Path.Combine(dir, "mod.json")))
                {
                    return dir;
                }
            }

            string data = null;
            try
            {
                data = UnityEngine.Application.persistentDataPath;
            }
            catch (Exception)
            {
            }

            if (string.IsNullOrEmpty(data))
            {
                data = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                    "AppData", "LocalLow", "Colossal Order", "Cities Skylines II");
            }

            return Path.Combine(data, "Mods", "WsiiGuard");
        }

        private static void Log(string message)
        {
            string line = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ") + " [WsiiGuard] " + message;
            try
            {
                if (_logPath == null)
                {
                    _logPath = Path.Combine(ModDirectory(), "guard.log");
                }

                string dir = Path.GetDirectoryName(_logPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                File.AppendAllText(_logPath, line + Environment.NewLine);
            }
            catch (Exception)
            {
            }
        }
    }
}
