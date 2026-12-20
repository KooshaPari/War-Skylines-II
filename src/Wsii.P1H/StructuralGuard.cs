using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace Wsii.P1H
{
    /// <summary>
    /// Narrow structural-change guard for the WSII 0.1.1.50 native crash.
    ///
    /// Why this lives in the companion assembly rather than in WarSkylinesII: the only WSII source
    /// on this host is 0.1.1.47, which does not contain GroundIntegration at all, while the shipped
    /// binary is newer. Rebuilding WSII from that archive silently drops the ground-invasion layer,
    /// so the vendor binary stays untouched and the guard ships beside it.
    ///
    /// The crash is EntityManager:AddComponentData taking the structural-change path, reached from
    /// GroundInvasionSystem.LoadDefenses and WarStatisticsSystem.EnsureHistoryCity. A wildcard patch
    /// of whole OnUpdate methods previously produced InvalidProgramException, so exactly four named
    /// methods are patched, prefix only: no finalizer, no transpiler, no scan.
    ///
    /// Two measured defects are handled here:
    ///  1. Harmony identity differs between the assembly present at compile time and the one loaded
    ///     at runtime (2.3.3 exposes five-parameter Patch, 2.10.x also exposes six). The overload is
    ///     therefore chosen at runtime.
    ///  2. A companion mod can load before WarSkylinesII, so the target types may not exist yet.
    ///     Resolution is retried on AppDomain.AssemblyLoad until all four targets are covered.
    /// </summary>
    internal static class StructuralGuard
    {
        private const string HarmonyId = "kooshapari.wsii.guard";
        private const string LogFileName = "guard.log";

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
        private static string _logPath;
        private static bool _subscribed;
        private static bool _disabled;

        internal static int Install()
        {
            Log("OnLoad enter");
            Log("runtime harmony: " + DescribeHarmony());

            string dir = Mod.ResolveModDirectory();
            if (File.Exists(Path.Combine(dir, "disable_patch.flag")))
            {
                _disabled = true;
                Log("disabled by disable_patch.flag; no patches applied");
                return 0;
            }

            try
            {
                _harmony = new Harmony(HarmonyId);
                _patchMethod = ResolvePatchMethod();
                if (_patchMethod == null)
                {
                    Log("no usable Harmony.Patch overload found");
                    return 0;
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
            return Patched.Count;
        }

        internal static void Uninstall()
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
                if (_disabled || _harmony == null || _patchMethod == null || Pending.Count == 0)
                {
                    return;
                }

                HarmonyMethod prefix = new HarmonyMethod(typeof(StructuralGuard).GetMethod(nameof(Skip), BindingFlags.Static | BindingFlags.Public));
                List<string> resolvedNow = new List<string>();

                foreach (string spec in Pending.ToArray())
                {
                    int split = spec.IndexOf('|');
                    if (PatchOne(spec.Substring(0, split), spec.Substring(split + 1), prefix))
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

        private static void Log(string message)
        {
            string line = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ") + " [WsiiGuard] " + message;
            try
            {
                if (_logPath == null)
                {
                    _logPath = Path.Combine(Mod.ResolveModDirectory(), LogFileName);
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
