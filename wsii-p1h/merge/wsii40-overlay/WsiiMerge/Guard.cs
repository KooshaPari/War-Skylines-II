using System;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace Wsii.P1H
{
    /// <summary>
    /// Narrow structural-change guard, merged in from the standalone WsiiGuard mod so the
    /// deployment ships one assembly instead of three mod folders.
    ///
    /// Provenance: the WSII 0.1.1.50 crash is Unity.Entities EntityManager:AddComponentData
    /// taking the structural-change path, reached from GroundInvasionSystem and
    /// WarStatisticsSystem. A previous wildcard patch of whole OnUpdate methods produced
    /// InvalidProgramException on unrelated systems, so this installer patches exactly four
    /// named methods, prefix only. No finalizer, no transpiler, no wildcard scan.
    ///
    /// The Patch call is resolved by reflection on purpose. Measured 2026-12-01 on the first
    /// merged load: compiling against the 2.3-era 0Harmony in the mod set and then running
    /// against the older HarmonyLib already loaded by the loader produced
    /// MissingMethodException on Harmony.Patch(MethodBase, HarmonyMethod x5). Selecting the
    /// overload at runtime keeps this working whichever Harmony build wins the load race.
    /// </summary>
    internal static class Guard
    {
        private const string HarmonyId = "kooshapari.wsii.guard";
        private const string FolderName = "WarSkylinesII";

        private static readonly string[] Targets =
        {
            "WarSkylinesII.GroundIntegration.GroundInvasionSystem|OnUpdate",
            "WarSkylinesII.GroundIntegration.GroundInvasionSystem|LoadDefenses",
            "WarSkylinesII.Stats.WarStatisticsSystem|OnUpdate",
            "WarSkylinesII.Stats.WarStatisticsSystem|EnsureHistoryCity",
        };

        private static Harmony _harmony;
        private static MethodInfo _patchMethod;
        private static string _logPath;

        internal static int Install()
        {
            Log("OnLoad enter");
            Log("runtime harmony: " + DescribeHarmony());

            string dir = ModDirectory();
            if (File.Exists(Path.Combine(dir, "disable_patch.flag")))
            {
                Log("disabled by disable_patch.flag; no patches applied");
                return 0;
            }

            int applied = 0;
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
                var prefix = new HarmonyMethod(typeof(Guard).GetMethod(nameof(Skip), BindingFlags.Static | BindingFlags.Public));

                foreach (string entry in Targets)
                {
                    int split = entry.IndexOf('|');
                    applied += PatchOne(entry.Substring(0, split), entry.Substring(split + 1), prefix);
                }

                Log("patched method count: " + applied);
            }
            catch (Exception ex)
            {
                Log("OnLoad-ERROR " + ex.GetType().Name + ": " + ex.Message);
            }

            Log("OnLoad exit");
            return applied;
        }

        internal static void Uninstall()
        {
            try
            {
                if (_harmony != null)
                {
                    MethodInfo unpatchAll = typeof(Harmony).GetMethods(BindingFlags.Public | BindingFlags.Instance)
                        .FirstOrDefault(m => m.Name == "UnpatchAll" && m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType == typeof(string));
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

        /// <summary>Prefix that skips the original structural-change method entirely.</summary>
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
                return asm.GetName().Name + " " + asm.GetName().Version + " at " + asm.Location;
            }
            catch (Exception ex)
            {
                return "unavailable: " + ex.GetType().Name;
            }
        }

        private static int PatchOne(string typeName, string methodName, HarmonyMethod prefix)
        {
            Type type = ResolveType(typeName);

            if (type == null)
            {
                Log("target type unresolved: " + typeName);
                return 0;
            }

            MethodInfo target = type.GetMethod(methodName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (target == null)
            {
                Log("target method unresolved: " + typeName + "." + methodName);
                return 0;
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
                Log("patched " + typeName + "." + methodName);
                return 1;
            }
            catch (Exception ex)
            {
                Exception inner = ex is TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex;
                Log("patch-failed " + typeName + "." + methodName + " " + inner.GetType().Name + ": " + inner.Message);
                return 0;
            }
        }

        /// <summary>
        /// Looks in this assembly first. The targets live in the same assembly as the guard after
        /// the merge, and resolving locally removes the load-order race that made a separate guard
        /// mod report "target type unresolved" when WSII had not loaded yet.
        /// </summary>
        private static Type ResolveType(string typeName)
        {
            try
            {
                Type local = typeof(Guard).Assembly.GetType(typeName, false);
                if (local != null)
                {
                    return local;
                }
            }
            catch (Exception)
            {
            }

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
            string location = typeof(Guard).Assembly.Location;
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

            return Path.Combine(data, "Mods", FolderName);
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

            try
            {
                UnityEngine.Debug.Log(line);
            }
            catch (Exception)
            {
            }
        }
    }
}
