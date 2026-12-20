using System;
using System.IO;
using Game;
using Game.Modding;

namespace WarSkylinesII
{
    public sealed class Mod : IMod
    {
        public void OnLoad(UpdateSystem updateSystem)
        {
            WarLog.Initialize();
            WarLog.Info("War Skylines II v0.0.31.0 WORLD CONFLICT / DIPLOMACY / NEW DEFENSES loading - no war state, native upkeep entity, CustomChirps discovery or frontend UI is activated before a city exists.");

            updateSystem.UpdateAt<Core.WarBootstrapSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<Core.WarSimulationClockSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<Economy.WarFactoryProductionSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<Threats.ShahedFlightSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<Threats.MissileThreatFlightSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<Defense.RadarBuildingIntegrationSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<Defense.NativeDefensePlacementIntegrationSystem>(SystemUpdatePhase.UIUpdate);
            updateSystem.UpdateAfter<Defense.NativeDefenseRelocationSystem, Defense.NativeDefensePlacementIntegrationSystem>(SystemUpdatePhase.UIUpdate);
            updateSystem.UpdateAfter<Defense.DefenseCrewLifecycleSystem, Defense.NativeDefenseRelocationSystem>(SystemUpdatePhase.UIUpdate);
            updateSystem.UpdateAt<Defense.RadarTrackingSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<Defense.DefenseLogisticsSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<Combat.GepardFireControlSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<Combat.PatriotFireControlSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<Combat.AdvancedDefenseFireControlSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<Threats.AircraftCountermeasureSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<Threats.A10FlightSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<Combat.GunProjectileSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<Combat.PatriotMissileSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<Combat.AdvancedSamMissileSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<Combat.A10RocketSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<Threats.ShahedCrashSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<Threats.A10CrashSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<Threats.MissileDebrisSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<Combat.ShahedImpactEffectsSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<Combat.NativeImpactConsequencesSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAfter<Combat.CivilianCasualtyFinalizeSystem, Combat.NativeImpactConsequencesSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<Targeting.StrategicDamageRepairSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<Targeting.StrategicTargetingSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<Conflict.WarDirectorSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAfter<Strategic.StrategicWorldSimulationSystem, Conflict.WarDirectorSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAfter<Strategic.GeopoliticsSimulationSystem, Strategic.StrategicWorldSimulationSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAfter<Conflict.AttackWaveSystem, Strategic.GeopoliticsSimulationSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<Stats.WarStatisticsSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAfter<Integration.WarMediaIntegrationSystem, Stats.WarStatisticsSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<Stats.DefenseRatingSystem>(SystemUpdatePhase.GameSimulation);
            // Event cleanup must remain after statistics/debrief consumers.
            updateSystem.UpdateAfter<Core.WarEventAccountingSystem, Integration.WarMediaIntegrationSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<Debug.WarDebugSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<Threats.ShahedVisualSystem>(SystemUpdatePhase.CompleteRendering);
            updateSystem.UpdateAt<Threats.A10VisualSystem>(SystemUpdatePhase.CompleteRendering);
            updateSystem.UpdateAt<Threats.MissileThreatVisualSystem>(SystemUpdatePhase.CompleteRendering);
            updateSystem.UpdateAt<Visuals.ThreatEngineAudioSystem>(SystemUpdatePhase.CompleteRendering);
            updateSystem.UpdateAt<Defense.RadarDebugVisualSystem>(SystemUpdatePhase.CompleteRendering);
            updateSystem.UpdateAt<Defense.GepardDebugVisualSystem>(SystemUpdatePhase.CompleteRendering);
            updateSystem.UpdateAt<Defense.PatriotVisualSystem>(SystemUpdatePhase.CompleteRendering);
            updateSystem.UpdateAt<Defense.AdvancedDefenseVisualSystem>(SystemUpdatePhase.CompleteRendering);
            updateSystem.UpdateAt<Visuals.DestroyedDefenseVisualSystem>(SystemUpdatePhase.CompleteRendering);
            updateSystem.UpdateAt<Combat.GunTracerVisualSystem>(SystemUpdatePhase.CompleteRendering);
            updateSystem.UpdateAt<Combat.GunImpactFlashVisualSystem>(SystemUpdatePhase.CompleteRendering);
            updateSystem.UpdateAt<Combat.GepardMuzzleFlashVisualSystem>(SystemUpdatePhase.CompleteRendering);
            updateSystem.UpdateAt<Combat.PatriotMissileVisualSystem>(SystemUpdatePhase.CompleteRendering);
            updateSystem.UpdateAt<Combat.AdvancedSamMissileVisualSystem>(SystemUpdatePhase.CompleteRendering);
            updateSystem.UpdateAt<Combat.PantsirMuzzleFlashVisualSystem>(SystemUpdatePhase.CompleteRendering);
            updateSystem.UpdateAt<Combat.A10AttackVisualSystem>(SystemUpdatePhase.CompleteRendering);
            updateSystem.UpdateAt<Threats.ShahedCrashVisualSystem>(SystemUpdatePhase.CompleteRendering);
            updateSystem.UpdateAt<Threats.A10CrashVisualSystem>(SystemUpdatePhase.CompleteRendering);
            updateSystem.UpdateAt<Threats.AircraftFlareVisualSystem>(SystemUpdatePhase.CompleteRendering);
            updateSystem.UpdateAt<Threats.AircraftChaffVisualSystem>(SystemUpdatePhase.CompleteRendering);
            updateSystem.UpdateAt<Visuals.GroundImpactVisualSystem>(SystemUpdatePhase.CompleteRendering);
            // A mod-owned service-upkeep entity feeds the unmodified native budget pipeline.
            // BudgetApplySystem owns the recurring PlayerMoney write; WSII runs afterward and
            // credits only the native-attributable result into Military Funds.
            updateSystem.UpdateAfter<Economy.WarEconomySystem, Game.Simulation.BudgetApplySystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<UI.WarDebugUISystem>(SystemUpdatePhase.UIUpdate);
            Visuals.BundledPrefabRegistration.Start();

            // 0.2.0 single-entry merge. The narrow four-prefix structural guard installs first so
            // the crash-prone structural changes are skipped before any simulation system runs,
            // then the WsiiP1H probe/admission systems are hosted from this same assembly.
            Wsii.P1H.Guard.Install();
            Wsii.P1H.P1HHost.Install(updateSystem);
        }

        public void OnDispose()
        {
            Wsii.P1H.P1HHost.Dispose();

            Visuals.BundledPrefabRegistration.Stop();
            WarLog.Info("War Skylines II disposed.");
            WarLog.Shutdown();
        }
    }

    internal static class WarLog
    {
        private static readonly object Sync = new object();
        private static string _logPath;
        private static bool _initialized;

        internal static string LogPath => _logPath ?? string.Empty;
        internal static string DisplayPath => string.IsNullOrEmpty(_logPath) ? "Player.log (file logger unavailable)" : "Cities Skylines II\\Logs\\WarSkylinesII.log";

        internal static void Initialize()
        {
            if (_initialized) return;
            _initialized = true;

            try
            {
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                DirectoryInfo localDir = new DirectoryInfo(local);
                string appData = localDir.Parent != null ? localDir.Parent.FullName : local;
                string logs = Path.Combine(appData, "LocalLow", "Colossal Order", "Cities Skylines II", "Logs");
                Directory.CreateDirectory(logs);
                _logPath = Path.Combine(logs, "WarSkylinesII.log");
                File.WriteAllText(_logPath, string.Empty);
            }
            catch (Exception ex)
            {
                _logPath = null;
                try { UnityEngine.Debug.LogWarning("[WarSkylinesII] FILE LOGGER INIT FAILED: " + ex.Message); } catch { }
            }
        }

        internal static void Shutdown()
        {
            _initialized = false;
        }

        internal static void Info(string message) => Write("INFO", message);
        internal static void Warn(string message) => Write("WARN", message);
        internal static void Error(string message) => Write("ERROR", message);

        private static void Write(string level, string message)
        {
            string line = "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "] [" + level + "] [WarSkylinesII] " + message;
            try
            {
                if (level == "ERROR") UnityEngine.Debug.LogError(line);
                else if (level == "WARN") UnityEngine.Debug.LogWarning(line);
                else UnityEngine.Debug.Log(line);
            }
            catch { }

            try
            {
                lock (Sync)
                {
                    if (!string.IsNullOrEmpty(_logPath)) File.AppendAllText(_logPath, line + Environment.NewLine);
                }
            }
            catch { }
        }
    }
}
