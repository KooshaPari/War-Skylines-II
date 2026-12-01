using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace Wsii.P1H
{
    /// <summary>
    /// Structural-change guards merged in from WsiiPatch. WSII types are resolved entirely by
    /// reflection so a missing or renamed type is logged and skipped rather than throwing.
    /// The merge keeps the WsiiPatch kill switch name: disable_patch.flag (plus skip_structural.flag).
    /// </summary>
    internal static class StructuralPatches
    {
        internal const string HarmonyId = "WsiiP1H.StructuralChangeGuard";

        private static readonly string[] TargetTypeNames =
        {
            "WarSkylinesII.GroundIntegration.GroundInvasionSystem",
            "WarSkylinesII.Stats.WarStatisticsSystem",
            "WarSkylinesII.Combat.A10RocketSystem",
            "WarSkylinesII.Combat.CivilianCasualtyFinalizeSystem",
            "WarSkylinesII.Combat.ShahedImpactEffectsSystem",
            "WarSkylinesII.Conflict.WarDirectorSystem",
            "WarSkylinesII.Core.WarBootstrapSystem",
            "WarSkylinesII.Economy.WarFactoryProductionSystem",
            "WarSkylinesII.Threats.A10CrashSystem",
            "WarSkylinesII.Threats.AircraftCountermeasureSystem",
            "WarSkylinesII.Threats.MissileDebrisSystem",
            "WarSkylinesII.Threats.MissileThreatFlightSystem",
            "WarSkylinesII.Threats.ShahedFlightSystem",
        };

        private static readonly Dictionary<string, string[]> TargetMethods =
            new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            { "WarSkylinesII.GroundIntegration.GroundInvasionSystem", new[] { "OnUpdate", "LoadDefenses" } },
            { "WarSkylinesII.Stats.WarStatisticsSystem", new[] { "OnUpdate", "EnsureHistoryCity", "EnsureSingleton", "PersistWaveHistory" } },
            { "WarSkylinesII.Combat.A10RocketSystem", new[] { "OnUpdate" } },
            { "WarSkylinesII.Combat.CivilianCasualtyFinalizeSystem", new[] { "OnUpdate" } },
            { "WarSkylinesII.Combat.ShahedImpactEffectsSystem", new[] { "OnUpdate" } },
            { "WarSkylinesII.Conflict.WarDirectorSystem", new[] { "OnUpdate" } },
            { "WarSkylinesII.Core.WarBootstrapSystem", new[] { "OnUpdate" } },
            { "WarSkylinesII.Economy.WarFactoryProductionSystem", new[] { "OnUpdate" } },
            { "WarSkylinesII.Threats.A10CrashSystem", new[] { "OnUpdate" } },
            { "WarSkylinesII.Threats.AircraftCountermeasureSystem", new[] { "OnUpdate" } },
            { "WarSkylinesII.Threats.MissileDebrisSystem", new[] { "OnUpdate" } },
            { "WarSkylinesII.Threats.MissileThreatFlightSystem", new[] { "OnUpdate" } },
            { "WarSkylinesII.Threats.ShahedFlightSystem", new[] { "OnUpdate" } },
        };

        private static readonly object Gate = new object();
        private static Harmony _harmony;
        private static string _localLogPath;

        internal static void Install()
        {
            try
            {
                string modDir = Mod.ResolveModDirectory();
                _localLogPath = Path.Combine(modDir, "patch.log");
                Log("patch-install enter: mod-dir " + modDir);

                string disableFlag = Path.Combine(modDir, "disable_patch.flag");
                string skipFlag = Path.Combine(modDir, "skip_structural.flag");
                if (File.Exists(disableFlag) || File.Exists(skipFlag))
                {
                    Log("kill-switch present; no patches applied: " + (File.Exists(disableFlag) ? disableFlag : skipFlag));
                    return;
                }

                _harmony = new Harmony(HarmonyId);
                Log("Harmony instance created: " + HarmonyId);

                MethodInfo prefix = typeof(StructuralPatches).GetMethod(
                    nameof(Prefix), BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                MethodInfo finalizer = typeof(StructuralPatches).GetMethod(
                    nameof(Finalizer), BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);

                int patched = 0;
                foreach (string typeName in TargetTypeNames)
                {
                    Type target = ResolveType(typeName);
                    if (target == null)
                    {
                        Log("target type not found; skipped: " + typeName);
                        continue;
                    }

                    Log("target type resolved: " + target.AssemblyQualifiedName);
                    string[] methods;
                    if (!TargetMethods.TryGetValue(typeName, out methods))
                    {
                        methods = new[] { "OnUpdate" };
                    }

                    foreach (string methodName in methods)
                    {
                        patched += PatchMethods(target, methodName, prefix, finalizer);
                    }
                }

                Log("patched method count: " + patched);
            }
            catch (Exception ex)
            {
                Log("patch-install ERROR " + ex);
            }
        }

        internal static void Uninstall()
        {
            try
            {
                if (_harmony != null)
                {
                    _harmony.UnpatchAll(HarmonyId);
                    _harmony = null;
                    Log("Harmony patches removed");
                }
            }
            catch (Exception ex)
            {
                Log("patch-uninstall ERROR " + ex);
            }
        }

        private static Type ResolveType(string fullName)
        {
            try
            {
                foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    Type found = asm.GetType(fullName, false);
                    if (found != null)
                    {
                        return found;
                    }
                }

                Log("target not in loaded assemblies; probing WSII dll for " + fullName);
                string dataDir = Mod.DataDirectory();
                string[] candidates =
                {
                    Path.Combine(dataDir, "Mods", "WarSkylinesII", "WarSkylinesII.dll"),
                    Path.Combine(dataDir, "Mods", ".WarSkylinesII", "WarSkylinesII.dll")
                };

                foreach (string candidate in candidates)
                {
                    if (!File.Exists(candidate))
                    {
                        Log("candidate absent: " + candidate);
                        continue;
                    }

                    try
                    {
                        Assembly asm = Assembly.LoadFrom(candidate);
                        Type found = asm.GetType(fullName, false);
                        if (found != null)
                        {
                            return found;
                        }
                    }
                    catch (Exception ex)
                    {
                        Log("candidate load failed: " + candidate + " " + ex);
                    }
                }
            }
            catch (Exception ex)
            {
                Log("ResolveType ERROR " + fullName + " " + ex);
            }

            return null;
        }

        private static int PatchMethods(Type targetType, string methodName, MethodInfo prefix, MethodInfo finalizer)
        {
            try
            {
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.Static |
                                           BindingFlags.Public | BindingFlags.NonPublic;
                MethodInfo[] methods = targetType.GetMethods(flags);
                int patched = 0;
                foreach (MethodInfo original in methods)
                {
                    if (!string.Equals(original.Name, methodName, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    if (_harmony == null || prefix == null || finalizer == null)
                    {
                        Log("patch skipped (missing Harmony or patch method): " + targetType.FullName + "." + original.Name);
                        continue;
                    }

                    _harmony.Patch(original,
                        prefix: new HarmonyMethod(prefix),
                        finalizer: new HarmonyMethod(finalizer));
                    Log("patched " + targetType.FullName + "." + original.Name);
                    patched++;
                }

                if (patched == 0)
                {
                    Log("method not found: " + targetType.FullName + "." + methodName);
                }
                return patched;
            }
            catch (Exception ex)
            {
                Log("PatchMethods ERROR " + methodName + " " + ex);
                return 0;
            }
        }

        public static bool Prefix(MethodBase __originalMethod)
        {
            try
            {
                string modDir = Mod.ResolveModDirectory();
                string disableFlag = Path.Combine(modDir, "disable_patch.flag");
                string skipFlag = Path.Combine(modDir, "skip_structural.flag");
                if (File.Exists(disableFlag) || File.Exists(skipFlag))
                {
                    Log("skipped (flag) " + Describe(__originalMethod));
                    return false;
                }
            }
            catch
            {
                // Never throw from a patch.
            }
            return true;
        }

        public static void Finalizer(MethodBase __originalMethod, ref Exception __exception)
        {
            if (__exception != null)
            {
                try
                {
                    Log("caught exception in " + Describe(__originalMethod) + ": " + __exception);
                }
                catch
                {
                    // Never throw from a patch.
                }
                __exception = null;
            }
        }

        private static string Describe(MethodBase method)
        {
            if (method == null)
            {
                return "<unknown>";
            }
            string type = method.DeclaringType != null ? method.DeclaringType.FullName : "<unknown-type>";
            return type + "." + method.Name;
        }

        internal static void Log(string message)
        {
            string line = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ") + " [WsiiP1H-patch] " + message;
            lock (Gate)
            {
                WriteLine(Path.Combine(Mod.ResolveModDirectory(), "patch.log"), line);
                if (!string.IsNullOrEmpty(_localLogPath))
                {
                    WriteLine(_localLogPath, line);
                }
            }

            try
            {
                Debug.Log(line);
            }
            catch
            {
                // Logging must never break the patch.
            }
        }

        private static void WriteLine(string path, string line)
        {
            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                File.AppendAllText(path, line + Environment.NewLine);
            }
            catch
            {
                // Logging must never break the patch.
            }
        }
    }
}
