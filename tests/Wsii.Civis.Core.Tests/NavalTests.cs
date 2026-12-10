using System;
using System.Linq;
using Wsii.Civis.Core.Naval;

namespace Wsii.Civis.Core.Tests
{
    /// <summary>WBS 3.2 naval core checks. Self-contained so Program.Main stays unchanged
    /// apart from one call and a check-count addition.</summary>
    public static class NavalTests
    {
        private static int _checks;

        public static int Run()
        {
            _checks = 0;

            var water = new TestWaterDepthField(1200);
            water.SetLand(5, 5).SetLand(6, 5).SetLand(7, 5).SetShallow(2, 2);
            var shore = new TestShorelineSampler();
            shore.SetSlope(6, 5, 5000).SetBlocked(7, 5);
            var grid = new WaterNavGrid(12, 12, water, shore);

            Assert(grid.Width == 12 && grid.Height == 12 && grid.CellSizeCm == NavalConstants.CellSizeCm,
                "water grid dimensions and vanilla cell size");
            Assert(grid.CanNavigate(new NavalCellCoord(0, 0), UnitClass.PatrolCraft)
                && grid.CanNavigate(new NavalCellCoord(0, 0), UnitClass.LandingCraft)
                && grid.CanNavigate(new NavalCellCoord(0, 0), UnitClass.Frigate)
                && grid.CanNavigate(new NavalCellCoord(0, 0), UnitClass.Carrier),
                "deep water satisfies every draft");
            Assert(grid.CanNavigate(new NavalCellCoord(2, 2), UnitClass.PatrolCraft)
                && grid.CanNavigate(new NavalCellCoord(2, 2), UnitClass.LandingCraft)
                && !grid.CanNavigate(new NavalCellCoord(2, 2), UnitClass.Frigate)
                && !grid.CanNavigate(new NavalCellCoord(2, 2), UnitClass.Carrier),
                "2 m shallow channel admits patrol/landing craft only");
            Assert(!grid.CanNavigate(new NavalCellCoord(5, 5), UnitClass.LandingCraft),
                "dry land is never navigable");
            Assert(!grid.CanNavigate(new NavalCellCoord(-1, 0), UnitClass.Frigate),
                "out-of-grid cells are rejected");
            Assert(NavalConstants.DraftCm(UnitClass.PatrolCraft) == 200
                && NavalConstants.DraftCm(UnitClass.LandingCraft) == 200
                && NavalConstants.DraftCm(UnitClass.Frigate) == 500
                && NavalConstants.DraftCm(UnitClass.Carrier) == 800,
                "documented draft limits 2/2/5/8 m");

            var start = new NavalCellCoord(0, 0);
            var shallow = new NavalCellCoord(2, 2);
            var deep = new NavalCellCoord(4, 0);
            Assert(grid.Route(start, shallow, UnitClass.PatrolCraft).Count > 0,
                "patrol craft routes into shallow water");
            Assert(grid.Route(start, shallow, UnitClass.Frigate).Count == 0,
                "frigate draft blocks shallow destination");
            var routeA = grid.Route(start, deep, UnitClass.Carrier);
            var routeB = grid.Route(start, deep, UnitClass.Carrier);
            Assert(routeA.Count == 5 && routeA[0].Equals(start) && routeA[4].Equals(deep),
                "deterministic route covers five cells");
            Assert(routeA.Count == routeB.Count && routeA[2].Equals(routeB[2]),
                "route search is reproducible");

            Assert(grid.Beachheads.Contains(new NavalCellCoord(5, 5)), "gentle shoreline is a beachhead");
            Assert(!grid.Beachheads.Contains(new NavalCellCoord(6, 5)), "steep shoreline is not a beachhead");
            Assert(!grid.Beachheads.Contains(new NavalCellCoord(7, 5)), "blocked shoreline is not a beachhead");
            Assert(grid.IsBeachhead(new NavalCellCoord(5, 5), UnitClass.LandingCraft) == false
                && grid.LandfallCell(new NavalCellCoord(5, 5)) == null,
                "dry beachhead itself is not navigable water");
            Assert(grid.IsBeachhead(new NavalCellCoord(4, 5), UnitClass.LandingCraft),
                "adjacent deep-water cell can beach");
            Assert(grid.LandfallCell(new NavalCellCoord(4, 5)).Value.Equals(new NavalCellCoord(5, 5)),
                "landfall resolves to the gentle dry cell");
            Assert(!grid.IsBeachhead(new NavalCellCoord(6, 4), UnitClass.LandingCraft),
                "steep shoreline cannot receive landing craft");
            Assert(grid.NearestBeachhead(start, UnitClass.LandingCraft).HasValue,
                "nearest beachhead is reachable from deep water");

            var fineGrid = new WaterNavGrid(12, 12, water, shore, NavalConstants.FineCellSizeCm);
            Assert(fineGrid.CellSizeCm == NavalConstants.FineCellSizeCm,
                "MapExt2 32 m grid uses the same core");

            var world = new CivisWorldState();
            world.Polities[1] = new PolityState
            {
                PolityId = 1, Name = "Enemy Navy", HqSiteId = 201, Type = PolityType.Lord
            };
            world.Ledger.Post("polity:1", "cash", "opening_equity", 1000000L, "navy_fund", 0);
            world.Sites[200] = new BaseSiteState
            {
                SiteId = 200, Type = SiteType.NavalBase, OwnerPolityId = 0,
                Tile = new TileCoord(0, 0), SupplyLevelBp = CivisConstants.BasisPointsMax
            };
            world.Sites[201] = new BaseSiteState
            {
                SiteId = 201, Type = SiteType.Fort, OwnerPolityId = 1,
                Tile = new TileCoord(1, 0), HealthBp = CivisConstants.BasisPointsMax, MaxHealth = 10000
            };
            var store = new CivisStore(new CivisGoodsCatalog());
            store.Add("polity:0", "polity:0", "site:200", "fuel", 100L, 500L, 0);
            world.GetOrCreateRelation(0, 1).State = DiplomaticState.ActiveConflict;
            world.AttachCombat(new FlatTerrainHeightField(), new NoUrbanCoverSampler(), store);
            var navy = world.AttachNavy(grid, store);
            Assert(ReferenceEquals(navy, world.Navy), "world exposes its naval runtime");

            AddShip(world, 5100, 0, UnitClass.PatrolCraft, 200);
            AddShip(world, 5101, 0, UnitClass.Frigate, 200);
            AddShip(world, 5102, 0, UnitClass.Carrier, 200);
            AddShip(world, 5103, 0, UnitClass.LandingCraft, 200);
            AddShip(world, 5104, 0, UnitClass.LandingCraft, 200);
            AddShip(world, 5200, 1, UnitClass.PatrolCraft, 201);
            AddShip(world, 5201, 1, UnitClass.Frigate, 201);
            AddShip(world, 5300, 1, UnitClass.Fighter, 201);
            world.Units[5300].Domain = Domain.Air;
            world.Units[5300].WorldPosition = new Vec3(0f, 0f, 0f);
            world.Units[5400] = new UnitGroupState
            {
                UnitId = 5400, PolityId = 0, Domain = Domain.Land, Class = UnitClass.Infantry,
                HomeSiteId = 200, Tile = new TileCoord(5, 5), SubEntityCount = 8, ActiveSubEntities = 8
            };
            world.Combat.EnsureUnit(5400);
            world.Combat.Units[5400].Position = new CombatPoint(800000L, 800000L);

            uint[] navalIds = { 5100, 5101, 5102, 5103, 5104, 5200, 5201 };
            for (int i = 0; i < navalIds.Length; i++)
            {
                navy.EnsureUnit(navalIds[i]);
            }

            AssertThrows<NavalException>(() => navy.EnsureUnit(5400), "land platoon is not a naval unit");
            AssertThrows<NavalException>(() => navy.EnsureUnit(9999), "unknown naval unit rejected");

            Place(navy, 5100, 0, 0);
            Place(navy, 5101, 0, 0);
            Place(navy, 5102, 1, 0);
            Place(navy, 5103, 4, 5);
            Place(navy, 5104, 4, 5);
            Place(navy, 5200, 1, 0);
            Place(navy, 5201, 1, 0);

            Assert(!navy.SetDestination(5101, shallow), "frigate refuses shallow destination");
            Assert(navy.SetDestination(5101, new NavalCellCoord(4, 1)),
                "frigate accepts deep destination");
            Assert(navy.Units[5101].Route.Count == 6, "route stored on technical state");
            NavalTickResult sailing = navy.Tick(1);
            Assert(sailing.Moves == 1 && sailing.DraftDenials == 0,
                "vessel with a route advances one integer step");
            Assert(navy.Units[5101].RouteIndex == 1 && navy.Units[5101].Cell.Equals(start),
                "frigate advances along route one cell at a time");
            Assert(world.Units[5101].SupplyBp < CivisConstants.BasisPointsMax,
                "supply is consumed by naval movement");

            int siteHp = world.Sites[201].HealthBp;
            int ammo = world.Units[5101].AmmoBp;
            NavalTickResult bombard = navy.Tick(12, new[]
            {
                new NavalCommand { UnitId = 5101, Tick = 12, Ngfs = true, TargetSiteId = 201 }
            });
            Assert(bombard.NgfsShots == 1 && world.Sites[201].HealthBp == siteHp - NavalConstants.NgfsDamageBp,
                "Frigate NGFS damages hostile coastal site");
            Assert(world.Units[5101].AmmoBp == ammo - NavalConstants.NgfsAmmoBp,
                "NGFS consumes physical ammunition");
            NavalTickResult onCooldown = navy.Tick(13, new[]
            {
                new NavalCommand { UnitId = 5101, Tick = 13, Ngfs = true, TargetSiteId = 201 }
            });
            Assert(onCooldown.NgfsShots == 0
                && world.Sites[201].HealthBp == siteHp - NavalConstants.NgfsDamageBp,
                "NGFS is rate-limited by its cooldown");

            NavalTickResult repeated = navy.Tick(24, new[]
            {
                new NavalCommand { UnitId = 5101, Tick = 24, Ngfs = true, TargetSiteId = 201 }
            });
            Assert(repeated.NgfsShots == 1, "NGFS fires again after cooldown");

            int airHp = world.Units[5300].HealthBp;
            NavalTickResult sam = navy.Tick(32, new[]
            {
                new NavalCommand { UnitId = 5101, Tick = 32, Sam = true, TargetUnitId = 5300 }
            });
            Assert(sam.SamShots == 1 && world.Units[5300].HealthBp == airHp - NavalConstants.SamDamageBp,
                "Frigate coastal SAM damages hostile air track");
            world.GetOrCreateRelation(0, 1).State = DiplomaticState.Cooperative;
            NavalTickResult heldFire = navy.Tick(40, new[]
            {
                new NavalCommand { UnitId = 5101, Tick = 40, Sam = true, TargetUnitId = 5300 }
            });
            Assert(heldFire.SamShots == 0 && world.Units[5300].HealthBp == airHp - NavalConstants.SamDamageBp,
                "SAM holds fire on non-belligerent under existing ROE");

            world.GetOrCreateRelation(0, 1).State = DiplomaticState.ActiveConflict;
            Assert(navy.SetCarrierWing(5102, 6) && navy.CarrierBasingAvailable(5102),
                "Carrier hosts a wing while operational");
            Assert(!navy.SetCarrierWing(5102, NavalConstants.CarrierWingCapacity + 1),
                "Carrier wing capacity is bounded");
            world.Units[5102].SupplyBp = 0;
            Assert(!navy.CarrierBasingAvailable(5102), "starved Carrier cannot launch sorties");
            world.Units[5102].SupplyBp = CivisConstants.BasisPointsMax;

            int escortNear = navy.EscortProtectionBp(navy.Units[5100].Position, 0);
            Assert(escortNear == 0, "patrol on Hold gives no convoy protection");
            world.Units[5100].Order = UnitOrder.EscortConvoy;
            Assert(navy.EscortProtectionBp(navy.Units[5100].Position, 0) == NavalConstants.EscortProtectionBp,
                "friendly PatrolCraft on escort protects nearby convoy");
            Assert(navy.EscortProtectionBp(new CombatPoint(900000L, 900000L), 0) == 0,
                "distant escort gives no protection");
            Assert(navy.EscortProtectionBp(navy.Units[5100].Position, 1) == 0,
                "enemy escort never protects our convoy");

            navy.Embark(5103, 5400);
            Assert(world.Units[5400].EmbarkedUnitId == 5103 && navy.Units[5103].EmbarkedUnitId == 5400,
                "infantry embarks physically onto LandingCraft");
            AssertThrows<NavalException>(() => navy.Embark(5103, 5400), "loaded craft rejects a second load");
            byte embarkedSubEntities = world.Units[5400].ActiveSubEntities;
            NavalTickResult beaching = navy.Tick(50, new[]
            {
                new NavalCommand { UnitId = 5103, Tick = 50, Beach = true }
            });
            Assert(beaching.Beaches == 1 && beaching.Disembarks == 1,
                "LandingCraft beaches and disembarks");
            Assert(world.Units[5400].EmbarkedUnitId == 0 && navy.Units[5103].EmbarkedUnitId == 0,
                "embarkation link is cleared on landfall");
            Assert(world.Units[5400].Order == UnitOrder.AttackMove,
                "disembarked platoon re-enters land combat");
            Assert(world.Units[5400].ActiveSubEntities == embarkedSubEntities,
                "disembark conserves live sub-entities");
            Assert(world.Combat.Units[5400].Position.Equals(grid.PointOf(new NavalCellCoord(5, 5))),
                "land-combat tactical position is handed the physical landing point");

            navy.Embark(5104, 5400);
            world.Units[5104].HealthBp = NavalConstants.GunDamageBp;
            NavalTickResult sinking = navy.Tick(60, new[]
            {
                new NavalCommand { UnitId = 5201, Tick = 60, Fire = true, TargetUnitId = 5104 }
            });
            Assert(sinking.Sunk == 1 && navy.Units[5104].Sunk,
                "enemy naval gun sinks a LandingCraft at zero hull integrity");
            Assert(world.Units[5400].HealthBp == 0 && world.Units[5400].ActiveSubEntities == 0,
                "sinking a loaded craft kills embarked troops with physical conservation");
            Assert(navy.Units[5104].EmbarkedUnitId == 0 && world.Units[5400].EmbarkedUnitId == 0,
                "sinking clears the embarkation link");

            world.Units[5102].HealthBp = NavalConstants.GunDamageBp;
            navy.SetCarrierWing(5102, 8);
            navy.Tick(72, new[]
            {
                new NavalCommand { UnitId = 5201, Tick = 72, Fire = true, TargetUnitId = 5102 }
            });
            Assert(navy.Units[5102].Sunk && navy.Units[5102].WingCount == 0
                && !navy.CarrierBasingAvailable(5102),
                "sinking a Carrier destroys its basing capacity and releases the wing");

            Assert(navy.Tick(96).UpkeepMinor > 0L, "naval upkeep posts to the shared cash ledger");

            var save = new MemoryKeyedStream();
            world.Save(save);
            save.ResetForRead();
            CivisWorldState restored = CivisWorldState.Load(save);
            Assert(restored.Navy != null && restored.Navy.Units.Count == navy.Units.Count,
                "world strict save/load restores naval technical state");
            Assert(restored.Navy.Grid.Cells.Count == grid.Cells.Count
                && restored.Navy.Grid.Beachheads.Contains(new NavalCellCoord(5, 5)),
                "WaterNavGrid depth and beachhead flags round-trip");
            Assert(restored.Units[5400].Domain == Domain.Land
                && restored.Units[5400].ActiveSubEntities == world.Units[5400].ActiveSubEntities,
                "embarked/disembarked infantry survives persistence unchanged");
            Assert(string.Equals(world.ComputeStateChecksum(), restored.ComputeStateChecksum(),
                StringComparison.Ordinal), "naval world checksum is stable across strict round trip");
            Assert(!PostLoadValidation.HasErrors(PostLoadValidation.Validate(restored,
                new WorldGrid(12, 12))), "naval world passes post-load validation");

            var convoyProbe = new StubDepthProbe();
            var adapter = new ConvoyDepthProbeAdapter(convoyProbe);
            Assert(adapter.DepthCm(new CombatPoint(0L, 0L)) == 700
                && convoyProbe.LastNode == "0,0",
                "existing convoy depth probe is reused behind the naval interface");

            return _checks;
        }

        private static void AddShip(CivisWorldState world, uint id, uint polityId,
            UnitClass unitClass, uint homeSiteId)
        {
            world.Units[id] = new UnitGroupState
            {
                UnitId = id, PolityId = polityId, Domain = Domain.Sea, Class = unitClass,
                HomeSiteId = homeSiteId, Tile = new TileCoord(0, 0)
            };
        }

        private static void Place(NavalCombatSystem navy, uint id, int cellX, int cellY)
        {
            var coord = new NavalCellCoord(cellX, cellY);
            navy.Units[id].Position = navy.Grid.PointOf(coord);
            navy.Units[id].Cell = coord;
        }

        private static void Assert(bool condition, string message)
        {
            _checks++;
            if (!condition)
            {
                throw new InvalidOperationException("NAVAL ASSERTION FAILED: " + message);
            }
        }

        private static void AssertThrows<TException>(Action action, string message)
            where TException : Exception
        {
            _checks++;
            try
            {
                action();
            }
            catch (TException)
            {
                return;
            }

            throw new InvalidOperationException("EXPECTED " + typeof(TException).Name + ": " + message);
        }

        private sealed class StubDepthProbe : ICivisWaterDepthProbe
        {
            public string LastNode = string.Empty;

            public int DepthCentimetres(string node)
            {
                LastNode = node;
                return 700;
            }
        }
    }
}
