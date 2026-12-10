using System;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Colossal.UI.Binding;
using Game.UI;
using Wsii.Civis.Core;
using Wsii.Civis.Mod.Bridges;
using Wsii.Civis.Mod.Systems;

namespace Wsii.Civis.Mod.UI
{
    /// <summary>
    /// Coherent UI bindings for the WorldBox God Toolbar & Diplomacy Matrix.
    /// Uses CivisBindingNames constants exclusively, throttles value updates at >= 500 ms
    /// with dirty checking, and dispatches commands into ModificationEnd (works while paused).
    /// </summary>
    public sealed partial class CivisGodToolbarUISystem : UISystemBase
    {
        private const double UpdateThrottleSeconds = 0.5;

        private ValueBinding<string> _worldSummaryBinding;
        private ValueBinding<string> _politiesBinding;
        private ValueBinding<string> _relationsBinding;
        private ValueBinding<string> _godToolbarStateBinding;
        private ValueBinding<bool> _findItAvailableBinding;
        private ValueBinding<string> _prefabCatalogBinding;
        private ValueBinding<string> _supplyOverlayBinding;

        private string _lastWorldSummary = string.Empty;
        private string _lastPolities = string.Empty;
        private string _lastRelations = string.Empty;
        private string _lastToolbarState = string.Empty;
        private string _lastSupplyOverlay = string.Empty;
        private double _lastUpdateTime = -1.0;

        private CivisSimulationSystem _simSystem;
        private CivisCommandBarrierSystem _barrierSystem;
        private FindItReflectionBridge _findItBridge;
        private long _uiCommandCounter;

        protected override void OnCreate()
        {
            base.OnCreate();
            _simSystem = World.GetOrCreateSystemManaged<CivisSimulationSystem>();
            _barrierSystem = World.GetOrCreateSystemManaged<CivisCommandBarrierSystem>();
            _findItBridge = new FindItReflectionBridge();
            _findItBridge.ProbeOnce();

            AddBinding(_worldSummaryBinding = new ValueBinding<string>(CivisBindingNames.Group, CivisBindingNames.WorldSummary, "{}"));
            AddBinding(_politiesBinding = new ValueBinding<string>(CivisBindingNames.Group, CivisBindingNames.Polities, "[]"));
            AddBinding(_relationsBinding = new ValueBinding<string>(CivisBindingNames.Group, CivisBindingNames.Relations, "[]"));
            AddBinding(_godToolbarStateBinding = new ValueBinding<string>(CivisBindingNames.Group, CivisBindingNames.GodToolbarState, "{}"));
            AddBinding(_findItAvailableBinding = new ValueBinding<bool>(CivisBindingNames.Group, CivisBindingNames.FindItAvailable, _findItBridge.IsAvailable));
            AddBinding(_prefabCatalogBinding = new ValueBinding<string>(CivisBindingNames.Group, CivisBindingNames.PrefabCatalog, BuildCatalogJson()));
            AddBinding(_supplyOverlayBinding = new ValueBinding<string>(CivisBindingNames.Group, CivisBindingNames.SupplyOverlay, "{}"));

            AddBinding(new TriggerBinding<string>(CivisBindingNames.Group, CivisBindingNames.SpawnPolity, j => EnqueueFromJson("god.spawn_polity", j)));
            AddBinding(new TriggerBinding<string>(CivisBindingNames.Group, CivisBindingNames.PlaceBaseSite, j => EnqueueFromJson("god.place_base_site", j)));
            AddBinding(new TriggerBinding<string>(CivisBindingNames.Group, CivisBindingNames.PaintTile, j => EnqueueFromJson("god.paint_tile", j)));
            AddBinding(new TriggerBinding<string>(CivisBindingNames.Group, CivisBindingNames.SpawnUnit, j => EnqueueFromJson("god.spawn_unit", j)));
            AddBinding(new TriggerBinding<string>(CivisBindingNames.Group, CivisBindingNames.WhisperOfWar, j => EnqueueFromJson("god.whisper_of_war", j)));
            AddBinding(new TriggerBinding<string>(CivisBindingNames.Group, CivisBindingNames.ForcePeace, j => EnqueueFromJson("god.force_peace", j)));
            AddBinding(new TriggerBinding<string>(CivisBindingNames.Group, CivisBindingNames.TriggerRebellion, j => EnqueueFromJson("god.trigger_rebellion", j)));
            AddBinding(new TriggerBinding<string>(CivisBindingNames.Group, CivisBindingNames.SetPolityFlags, j => EnqueueFromJson("god.set_polity_flags", j)));
            AddBinding(new TriggerBinding<string>(CivisBindingNames.Group, CivisBindingNames.ProposeTreaty, j => EnqueueFromJson("diplomacy.propose_treaty", j)));
            AddBinding(new TriggerBinding<string>(CivisBindingNames.Group, CivisBindingNames.NegotiatePeace, j => EnqueueFromJson("diplomacy.negotiate_peace", j)));
            AddBinding(new TriggerBinding<string>(CivisBindingNames.Group, CivisBindingNames.OpenFindItPicker, HandleOpenFindItPicker));
        }

        protected override void OnUpdate()
        {
            double now = UnityEngine.Time.unscaledTime;
            if (_lastUpdateTime >= 0.0 && (now - _lastUpdateTime) < UpdateThrottleSeconds)
            {
                return;
            }

            _lastUpdateTime = now;
            CivisWorldState world = _simSystem != null ? _simSystem.State : null;
            if (world == null)
            {
                return;
            }

            string summary = world.ToJsonSummary();
            if (!string.Equals(summary, _lastWorldSummary, StringComparison.Ordinal))
            {
                _lastWorldSummary = summary;
                _worldSummaryBinding.Update(summary);
            }

            string politiesJson = BuildPolitiesJson(world);
            if (!string.Equals(politiesJson, _lastPolities, StringComparison.Ordinal))
            {
                _lastPolities = politiesJson;
                _politiesBinding.Update(politiesJson);
            }

            string relationsJson = BuildRelationsJson(world);
            if (!string.Equals(relationsJson, _lastRelations, StringComparison.Ordinal))
            {
                _lastRelations = relationsJson;
                _relationsBinding.Update(relationsJson);
            }

            string toolbarState = BuildToolbarStateJson(world);
            if (!string.Equals(toolbarState, _lastToolbarState, StringComparison.Ordinal))
            {
                _lastToolbarState = toolbarState;
                _godToolbarStateBinding.Update(toolbarState);
            }

            string supplyOverlay = world.BuildSupplyOverlayJson();
            if (!string.Equals(supplyOverlay, _lastSupplyOverlay, StringComparison.Ordinal))
            {
                _lastSupplyOverlay = supplyOverlay;
                _supplyOverlayBinding.Update(supplyOverlay);
            }
        }

        private void HandleOpenFindItPicker(string filterJson)
        {
            string filter = ExtractString(filterJson, "prefab_id", string.Empty);
            _findItBridge.TryOpenPrefabPicker(filter);
            _findItAvailableBinding.Update(_findItBridge.IsAvailable);
        }

        private void EnqueueFromJson(string commandType, string json)
        {
            CivisWorldState world = _simSystem.State;
            _uiCommandCounter++;

            var env = new CivisCommandEnvelope
            {
                Schema = "civitas.p1.command",
                Version = 1,
                CityId = world.CityId,
                CommandId = "ui-" + commandType + "-" + _uiCommandCounter.ToString(CultureInfo.InvariantCulture),
                ActorKind = commandType.StartsWith("god.", StringComparison.Ordinal)
                    ? CommandActorKind.God
                    : CommandActorKind.Player,
                ActorId = "worldbox_toolbar_ui",
                ExpectedRevision = world.Commands.Revision,
                RequestedTick = world.CurrentTick,
                Type = commandType,
                SourcePolityId = (uint)Math.Max(0, ExtractInt(json, "source_polity_id", 0)),
                TargetPolityId = (uint)Math.Max(0, ExtractInt(json, "target_polity_id", 0)),
                SiteId = (uint)Math.Max(0, ExtractInt(json, "site_id", 0)),
                TileX = ExtractInt(json, "tile_x", 0),
                TileY = ExtractInt(json, "tile_y", 0),
                AggressionBp = ExtractInt(json, "aggression_bp", 3000),
                PrefabId = ExtractString(json, "prefab_id", _findItBridge.LastSelectedPrefabId),
                Name = ExtractString(json, "name", string.Empty)
            };

            if (Enum.TryParse<PolityType>(ExtractString(json, "polity_type", "Lord"), true, out var pt))
            {
                env.PolityType = pt;
            }

            if (Enum.TryParse<SiteType>(ExtractString(json, "site_type", "AuxBase"), true, out var st))
            {
                env.SiteType = st;
            }

            if (Enum.TryParse<TreatyType>(ExtractString(json, "treaty_type", "Trade"), true, out var tt))
            {
                env.TreatyType = tt;
            }

            if (Enum.TryParse<WarGoalType>(ExtractString(json, "war_goal_type", "AnnexTile"), true, out var wg))
            {
                env.WarGoalType = wg;
            }

            int flagsInt = ExtractInt(json, "flags_mask", (int)(PolityFlags.AiEnabled | PolityFlags.TradeEnabled));
            env.PolityFlags = (PolityFlags)flagsInt;

            _barrierSystem.Enqueue(env);
        }

        private string BuildCatalogJson()
        {
            var catalog = _findItBridge.GetFallbackCatalog();
            var sb = new StringBuilder("[");
            for (int i = 0; i < catalog.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append("{\"prefab_id\":\"").Append(Escape(catalog[i].PrefabId))
                    .Append("\",\"display_name\":\"").Append(Escape(catalog[i].DisplayName))
                    .Append("\",\"category\":\"").Append(Escape(catalog[i].Category))
                    .Append("\"}");
            }

            sb.Append(']');
            return sb.ToString();
        }

        private static string BuildPolitiesJson(CivisWorldState world)
        {
            var sb = new StringBuilder("[");
            int idx = 0;
            foreach (var p in world.Polities.Values)
            {
                if (idx++ > 0) sb.Append(',');
                sb.Append("{\"polity_id\":").Append(p.PolityId)
                    .Append(",\"name\":\"").Append(Escape(p.Name))
                    .Append("\",\"polity_type\":\"").Append(p.Type)
                    .Append("\",\"treasury_minor\":").Append(p.TreasuryMinor)
                    .Append(",\"aggression_bp\":").Append(p.AggressionBp)
                    .Append(",\"flags_mask\":").Append((int)p.Flags)
                    .Append(",\"tile_count\":").Append(p.OwnedTiles.Count)
                    .Append('}');
            }

            sb.Append(']');
            return sb.ToString();
        }

        private static string BuildRelationsJson(CivisWorldState world)
        {
            var sb = new StringBuilder("[");
            int idx = 0;
            foreach (var r in world.Relations.Values)
            {
                if (idx++ > 0) sb.Append(',');
                sb.Append("{\"polity_lo\":").Append(r.Pair.Lo)
                    .Append(",\"polity_hi\":").Append(r.Pair.Hi)
                    .Append(",\"diplomatic_state\":\"").Append(r.State)
                    .Append("\",\"standing\":").Append(r.Standing)
                    .Append(",\"border_tension_milli\":").Append(r.BorderTensionMilli)
                    .Append(",\"treaty_count\":").Append(r.Treaties.Count)
                    .Append('}');
            }

            sb.Append(']');
            return sb.ToString();
        }

        private string BuildToolbarStateJson(CivisWorldState world)
        {
            return string.Concat(
                "{\"revision\":", world.Commands.Revision.ToString(CultureInfo.InvariantCulture),
                ",\"tick\":", world.CurrentTick.ToString(CultureInfo.InvariantCulture),
                ",\"world_size_meters\":", ((int)world.WorldSizeMeters).ToString(CultureInfo.InvariantCulture),
                ",\"grid_dimension\":", world.GridDimension.ToString(CultureInfo.InvariantCulture),
                ",\"selected_prefab\":\"", Escape(_findItBridge.LastSelectedPrefabId), "\"}");
        }

        private static string ExtractString(string json, string key, string fallback)
        {
            if (string.IsNullOrEmpty(json)) return fallback;
            var m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*\"([^\"]*)\"");
            return m.Success ? m.Groups[1].Value : fallback;
        }

        private static int ExtractInt(string json, string key, int fallback)
        {
            if (string.IsNullOrEmpty(json)) return fallback;
            var m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*(-?\\d+)");
            return m.Success && int.TryParse(m.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v)
                ? v
                : fallback;
        }

        private static string Escape(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"");
        }
    }
}
