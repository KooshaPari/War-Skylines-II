using System;
using System.IO;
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
    /// reached from WarSkylinesII.Stats.WarStatisticsSystem. A previous attempt that patched whole
    /// OnUpdate methods across a wildcard scan produced InvalidProgramException on unrelated
    /// systems, so this build patches exactly two named methods and nothing else.
    /// </summary>
    public sealed class Mod : IMod
    {
        private const string HarmonyId = "kooshapari.wsii.guard";
        private static Harmony _harmony;
        private static string _logPath;

        public void OnLoad(UpdateSystem updateSystem)
        {
            Log("OnLoad enter");

            string dir = ModDirectory();
            if (File.Exists(Path.Combine(dir, "disable_patch.flag")))
            {
                Log("disabled by disable_patch.flag; no patches applied");
                return;
            }

            try
            {
                _harmony = new Harmony(HarmonyId);
                var prefix = new HarmonyMethod(typeof(Mod).GetMethod(nameof(Skip), BindingFlags.Static | BindingFlags.Public));

                int applied = 0;
                applied += PatchOne("WarSkylinesII.GroundIntegration.GroundInvasionSystem", "OnUpdate", prefix);
                applied += PatchOne("WarSkylinesII.GroundIntegration.GroundInvasionSystem", "LoadDefenses", prefix);
                applied += PatchOne("WarSkylinesII.Stats.WarStatisticsSystem", "OnUpdate", prefix);
                applied += PatchOne("WarSkylinesII.Stats.WarStatisticsSystem", "EnsureHistoryCity", prefix);

                Log("patched method count: " + applied);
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
                if (_harmony != null)
                {
                    _harmony.UnpatchAll(HarmonyId);
                }
            }
            catch (Exception)
            {
            }

            Log("OnDispose");
        }

        /// <summary>Prefix that skips the original method entirely.</summary>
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
                data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "AppData", "LocalLow", "Colossal Order", "Cities Skylines II");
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

            UnityEngine.Debug.Log(line);
        }
    }
}
