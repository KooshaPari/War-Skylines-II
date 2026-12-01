using System;
using System.IO;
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
        private static string _logPath;

        internal static int Install()
        {
            Log("OnLoad enter");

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
                    _harmony.UnpatchSelf();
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

        private static int PatchOne(string typeName, string methodName, HarmonyMethod prefix)
        {
            Type type = null;
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    type = asm.GetType(typeName, false);
                }
                catch (Exception)
                {
                    type = null;
                }

                if (type != null)
                {
                    break;
                }
            }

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
                _harmony.Patch(target, prefix: prefix);
                Log("patched " + typeName + "." + methodName);
                return 1;
            }
            catch (Exception ex)
            {
                Log("patch-failed " + typeName + "." + methodName + " " + ex.GetType().Name + ": " + ex.Message);
                return 0;
            }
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
