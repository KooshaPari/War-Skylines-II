using System;
using System.Collections.Generic;
using Wsii.Civis.Core.Naval;

namespace Wsii.Civis.Core
{
    /// <summary>
    /// One post-load validation finding. Tolerance categories match the docs-3 quality
    /// gates; orphaned-entity findings are always errors (CIVIC017 zero-orphan rule).
    /// </summary>
    public sealed class PostLoadFinding
    {
        public string Code;
        public string Message;
        public bool Error;
    }

    /// <summary>
    /// Unity-free logic for the Deserialize-phase PLVS. The Mod system just calls
    /// Validate(world, grid) and reports the returned findings.
    /// </summary>
    public static class PostLoadValidation
    {
        public static List<PostLoadFinding> Validate(CivisWorldState world, WorldGrid grid)
        {
            if (world == null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (grid == null)
            {
                throw new ArgumentNullException(nameof(grid));
            }

            var findings = new List<PostLoadFinding>();

            world.EnsurePlayerPolitySeeded();
            Add(findings, "player_seeded", "Player polity ensured after load", false);

            try
            {
                world.Ledger.AssertInvariants();
                Add(findings, "ledger_invariants", "Double-entry ledger invariants hold", false);
            }
            catch (LedgerException ex)
            {
                Add(findings, "ledger_invariants", ex.Message, true);
            }

            foreach (var p in world.Polities.Values)
            {
                if (p.HqSiteId != 0 && !world.Sites.ContainsKey(p.HqSiteId))
                {
                    Add(findings, "orphan_hq_site",
                        "Polity " + p.PolityId + " points at missing HQ site " + p.HqSiteId, true);
                }

                foreach (var tile in p.OwnedTiles)
                {
                    if (!grid.Contains(tile))
                    {
                        Add(findings, "tile_out_of_range",
                            "Polity " + p.PolityId + " owns tile " + tile + " outside " +
                            grid.Width + "x" + grid.Height + " grid", true);
                    }
                }
            }

            foreach (var s in world.Sites.Values)
            {
                if (!world.Polities.ContainsKey(s.OwnerPolityId))
                {
                    Add(findings, "orphan_site_owner",
                        "Site " + s.SiteId + " owned by missing polity " + s.OwnerPolityId, true);
                }

                if (!grid.Contains(s.Tile))
                {
                    Add(findings, "tile_out_of_range",
                        "Site " + s.SiteId + " tile " + s.Tile + " outside grid", true);
                }
            }

            foreach (var u in world.Units.Values)
            {
                if (!world.Polities.ContainsKey(u.PolityId))
                {
                    Add(findings, "orphan_unit_polity",
                        "Unit " + u.UnitId + " belongs to missing polity " + u.PolityId, true);
                }

                if (!world.Sites.ContainsKey(u.HomeSiteId))
                {
                    Add(findings, "orphan_unit_home",
                        "Unit " + u.UnitId + " home site " + u.HomeSiteId + " is missing", true);
                }
            }

            foreach (var pair in world.Relations.Keys)
            {
                if (!world.Polities.ContainsKey(pair.Lo) || !world.Polities.ContainsKey(pair.Hi))
                {
                    Add(findings, "orphan_relation_polity",
                        "Relation " + pair + " references a missing polity", true);
                }
            }

            if (world.Combat != null)
            {
                foreach (var entry in world.Combat.Units)
                {
                    CombatUnitState tech = entry.Value;
                    if (!world.Units.TryGetValue(tech.UnitId, out var unit))
                    {
                        Add(findings, "orphan_combat_unit",
                            "Combat unit " + tech.UnitId + " has no canonical UnitGroupState", true);
                        continue;
                    }

                    if (unit.PolityId != tech.PolityId)
                    {
                        Add(findings, "combat_polity_mismatch",
                            "Combat unit " + tech.UnitId + " polity differs from canonical state", true);
                    }

                    if (tech.HullConfigured && !tech.Hull.IsInitialized)
                    {
                        Add(findings, "combat_hull_missing",
                            "Combat unit " + tech.UnitId + " has an uninitialized hull", true);
                    }

                    if (tech.CaptureTargetSiteId != 0 &&
                        !world.Sites.ContainsKey(tech.CaptureTargetSiteId))
                    {
                        Add(findings, "orphan_capture_site",
                            "Combat unit " + tech.UnitId + " targets missing site " +
                            tech.CaptureTargetSiteId, true);
                    }
                }
            }

            if (world.Navy != null)
            {
                foreach (var entry in world.Navy.Units)
                {
                    NavalUnitState vessel = entry.Value;
                    if (!world.Units.TryGetValue(vessel.UnitId, out var unit))
                    {
                        Add(findings, "orphan_naval_unit",
                            "Naval unit " + vessel.UnitId + " has no canonical UnitGroupState", true);
                        continue;
                    }

                    if (unit.PolityId != vessel.PolityId)
                    {
                        Add(findings, "naval_polity_mismatch",
                            "Naval unit " + vessel.UnitId + " polity differs from canonical state", true);
                    }

                    if (!world.Navy.Grid.Contains(vessel.Cell))
                    {
                        Add(findings, "naval_cell_out_of_range",
                            "Naval unit " + vessel.UnitId + " cell " + vessel.Cell +
                            " outside the WaterNavGrid", true);
                    }

                    if (vessel.EmbarkedUnitId != 0 && !world.Units.ContainsKey(vessel.EmbarkedUnitId))
                    {
                        Add(findings, "orphan_embarked_unit",
                            "Naval unit " + vessel.UnitId + " embarks missing unit " +
                            vessel.EmbarkedUnitId, true);
                    }
                }
            }

            return findings;
        }

        public static bool HasErrors(List<PostLoadFinding> findings)
        {
            if (findings == null)
            {
                throw new ArgumentNullException(nameof(findings));
            }

            for (int i = 0; i < findings.Count; i++)
            {
                if (findings[i].Error)
                {
                    return true;
                }
            }

            return false;
        }

        private static void Add(List<PostLoadFinding> findings, string code, string message, bool error)
        {
            findings.Add(new PostLoadFinding { Code = code, Message = message, Error = error });
        }
    }
}
