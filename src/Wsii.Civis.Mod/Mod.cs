using System;
using System.IO;
using Colossal.Logging;
using Game;
using Game.Modding;
using Game.SceneFlow;
using Wsii.Civis.Mod.Systems;
using Wsii.Civis.Mod.TestBridge;
using Wsii.Civis.Mod.UI;

namespace Wsii.Civis.Mod
{
    /// <summary>
    /// Cities: Skylines II entry point for Wsii.Civis.
    /// Applies CivicWarfare's logger anti-crash configuration, resolves executable mod directory
    /// safely despite empty Assembly.Location, and registers GameSimulation, ModificationEnd,
    /// Deserialize/PLVS, and localhost TestBridge systems.
    /// </summary>
    public sealed class Mod : IMod
    {
        public const string ModName = "WsiiCivis";
        public const string FolderName = "WsiiCivis";

        public static volatile bool IsUnloading;

        private static readonly bool PrevLogRotated = RotatePreviousLog();

        public static readonly ILog Log = LogManager
            .GetLogger(ModName)
            .SetShowsErrorsInUI(false)
            .SetBacktraceEnabled(false)
            .SetLogStackTrace(false)
            .SetShowsStackTraceAboveLevels(Level.Error);

        static Mod()
        {
            Log.keepStreamOpen = true;
            Log.SetEffectiveness(Level.Info);
        }

        public static string ModDirectory { get; private set; }

        public void OnLoad(UpdateSystem updateSystem)
        {
            IsUnloading = false;
            _ = PrevLogRotated;
            ModDirectory = ResolveModDirectory();
            Log.Info("OnLoad enter dir=" + ModDirectory);

            try
            {
                updateSystem.UpdateAt<CivisSimulationSystem>(SystemUpdatePhase.GameSimulation);
                // Canonical PR-chain systems (land/air) plus main's additive convoy/naval bridges.
                updateSystem.UpdateAt<CivisLandCombatSystem>(SystemUpdatePhase.GameSimulation);
                updateSystem.UpdateAt<CivisAirSystem>(SystemUpdatePhase.GameSimulation);
                updateSystem.UpdateAt<CivisConvoySystem>(SystemUpdatePhase.GameSimulation);
                updateSystem.UpdateAt<CivisNavalSystem>(SystemUpdatePhase.GameSimulation);
                updateSystem.UpdateAt<CivisAirbaseSystem>(SystemUpdatePhase.GameSimulation);
                updateSystem.UpdateAt<CivisLordAiSystem>(SystemUpdatePhase.GameSimulation);
                updateSystem.UpdateAt<CivisCommandBarrierSystem>(SystemUpdatePhase.ModificationEnd);
                updateSystem.UpdateAt<CivisPostLoadValidationSystem>(SystemUpdatePhase.Deserialize);
                updateSystem.UpdateAt<CivisGodToolbarUISystem>(SystemUpdatePhase.UIUpdate);
                updateSystem.UpdateAt<CivisTestBridgeSystem>(SystemUpdatePhase.UIUpdate);
                updateSystem.UpdateAt<CivisTestBridgeSystem>(SystemUpdatePhase.ModificationEnd);

                Log.Info("OnLoad exit systems=11");
            }
            catch (Exception ex)
            {
                Log.Error(ex, "OnLoad failed");
            }
        }

        public void OnDispose()
        {
            IsUnloading = true;
            Log.Info("OnDispose");
        }

        private string ResolveModDirectory()
        {
            try
            {
                if (GameManager.instance != null
                    && GameManager.instance.modManager != null
                    && GameManager.instance.modManager.TryGetExecutableAsset(this, out var asset)
                    && !string.IsNullOrEmpty(asset.path))
                {
                    string dir = Path.GetDirectoryName(asset.path);
                    if (!string.IsNullOrEmpty(dir))
                    {
                        return dir;
                    }
                }
            }
            catch (Exception)
            {
                // Fall back to persistentDataPath below when ModManager is unavailable.
            }

            return Path.Combine(GetLogsOrDataRoot(), "Mods", FolderName);
        }

        private static bool RotatePreviousLog()
        {
            try
            {
                string logsDir = Path.Combine(GetLogsOrDataRoot(), "Logs");
                string current = Path.Combine(logsDir, ModName + ".log");
                string prev = Path.Combine(logsDir, ModName + "-prev.log");
                if (File.Exists(current))
                {
                    if (File.Exists(prev))
                    {
                        File.Delete(prev);
                    }

                    File.Move(current, prev);
                }

                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static string GetLogsOrDataRoot()
        {
            try
            {
                string persistent = UnityEngine.Application.persistentDataPath;
                if (!string.IsNullOrEmpty(persistent))
                {
                    return persistent;
                }
            }
            catch (Exception)
            {
                // Fall back when Unity Application is unavailable.
            }

            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                "AppData",
                "LocalLow",
                "Colossal Order",
                "Cities Skylines II");
        }
    }
}
