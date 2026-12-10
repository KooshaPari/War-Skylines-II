namespace Wsii.Civis.Core
{
    /// <summary>
    /// Single source of truth for CS2 Coherent UI ValueBinding and TriggerBinding names.
    /// Verified 1:1 against src/Wsii.Civis.UI/src/bindings.ts by check-coherent-ui.mjs.
    /// </summary>
    public static class CivisBindingNames
    {
        public const string Group = "WsiiCivis";

        // Value Bindings
        public const string WorldSummary = "worldSummary";
        public const string Polities = "polities";
        public const string Relations = "relations";
        public const string GodToolbarState = "godToolbarState";
        public const string FindItAvailable = "findItAvailable";
        public const string PrefabCatalog = "prefabCatalog";
        public const string SupplyOverlay = "supplyOverlay";

        // Trigger Bindings
        public const string SpawnPolity = "spawnPolity";
        public const string PlaceBaseSite = "placeBaseSite";
        public const string PaintTile = "paintTile";
        public const string SpawnUnit = "spawnUnit";
        public const string WhisperOfWar = "whisperOfWar";
        public const string ForcePeace = "forcePeace";
        public const string TriggerRebellion = "triggerRebellion";
        public const string SetPolityFlags = "setPolityFlags";
        public const string ProposeTreaty = "proposeTreaty";
        public const string NegotiatePeace = "negotiatePeace";
        public const string OpenFindItPicker = "openFindItPicker";
    }
}
