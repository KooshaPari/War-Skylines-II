@civis-mvp @continuous-world
Feature: Civis MVP — Continuous On-Map Combined-Arms & Neutral Diplomacy Sandbox
  As a Civis player in Cities: Skylines II
  I want on-map Lords, Auxiliary Bases, physical trade/supply convoys, WorldBox god controls,
  and standing Air/Sea/Land forces in a continuous persistent world with no wave clocks or match-end screens
  So that I can build my city, trade, negotiate, or wage combined-arms warfare on my own terms.

  # ---------------------------------------------------------------------------
  # SLICE 0 — Repo Hygiene, Companion Host & Launch Guardrails
  # ---------------------------------------------------------------------------

  @slice-0 @tier-0 @tier-2 @AC-18 @AC-20 @AC-28
  Scenario: Companion mod boots via cs2ctl with idempotent CommandLedger and zero direct exe launches
    Given the repository passes "python3 tools/selftest-cs2ctl.py" with zero direct Cities2.exe launch violations
    And the consolidated Wsii.P1H companion mod compiles cleanly for net48 with deterministic output
    When CS2 is launched through "tools/cs2ctl.py launch" and "tools/cs2ctl.py play" with autoload enabled
    Then "p1h.log" records "OnLoad exit", fixture admission "accepted=2 replayed=1 rejected=5", and a fresh "GameSimulation" heartbeat
    And "Player.log" contains zero "[CRITICAL]", "NullReferenceException", "InvalidProgramException", or "MissedDependenciesError" entries

  # ---------------------------------------------------------------------------
  # SLICE 1 — The Living Map: Neutral-by-Default Polities & WorldBox Controls
  # ---------------------------------------------------------------------------

  @slice-1 @tier-1 @tier-2 @AC-14 @AC-24
  Scenario: Neutral Lords coexist peacefully on spawn with zero scripted wave timers
    Given a running CS2 map with Player Main City (polity_id 0) at tile (11,11)
    And a Major Lord "Baroness Vane" (polity_id 1) spawned via GodCommand "SpawnPolity" at outer tile (4,4) with AiEnabled true
    And a second Major Lord "Archduke Kael" (polity_id 2) spawned via GodCommand "SpawnPolity" at outer tile (18,18) with AiEnabled true
    When the simulation advances 10 in-game minutes with AI Autonomy enabled
    Then pairwise DiplomaticRelation between polity 0 and polity 1 remains "Cooperative" with standing 0
    And pairwise DiplomaticRelation between polity 0 and polity 2 remains "Cooperative" with standing 0
    And zero combat damage events are logged against Player entities
    And zero wave-timer or countdown spawn events occur

  @slice-1 @tier-1 @tier-2 @AC-20
  Scenario: WorldBox WhisperOfWar and ForcePeace control Lord-vs-Lord warfare cleanly
    Given two Neutral Lords "Baroness Vane" (polity_id 1) and "Archduke Kael" (polity_id 2) with standing garrisons
    When Player invokes GodCommand "WhisperOfWar" with source_polity_id 1 and target_polity_id 2
    Then pairwise DiplomaticRelation (1,2) transitions to "ActiveConflict" with casus_belli "GodIntervention"
    And "Baroness Vane" dispatches a standing CombatUnit toward "Archduke Kael" border territory
    When Player invokes GodCommand "ForcePeace" with source_polity_id 1 and target_polity_id 2
    Then pairwise DiplomaticRelation (1,2) transitions to "Cooperative" with standing >= 200
    And all active combat orders between polity 1 and polity 2 revert immediately to "RTB"
    And saving and reloading the ".cok" save preserves all Polity, BaseSite, and DiplomaticRelation states

  @slice-1 @tier-1 @tier-2 @AC-19
  Scenario: WorldBox God Toolbar triggers rear-area rebellion and degrades gracefully without Find It
    Given Lord "Ironhand" (polity_id 3) owns MainHQ at tile (2,18) and an outer FOB at tile (5,15)
    And optional mod "Find It" is not installed
    When Player opens the WorldBox God Toolbar and invokes GodCommand "TriggerRebellion" targeting Ironhand FOB at tile (5,15)
    Then the God Toolbar operates without exception using built-in fallback prefabs
    And the FOB at tile (5,15) transfers ownership to a newly created LocalFaction polity
    And pairwise DiplomaticRelation between Ironhand and the new LocalFaction is "ActiveConflict"

  # ---------------------------------------------------------------------------
  # SLICE 2 — Continuous Logistics, Integer Double-Entry & Peacetime Trade
  # ---------------------------------------------------------------------------

  @slice-2 @tier-0 @tier-1 @tier-2 @AC-02 @AC-04 @AC-05
  Scenario: Peacetime Trade Pact spawns physical cargo convoys and preserves double-entry conservation
    Given Player (polity_id 0) and Neutral Lord "Baroness Vane" (polity_id 1) have a continuous road connection between Player Depot and Lord MainHQ
    When Player signs a "Trade" treaty with polity 1 (trade_ratio_a_bp 5000, trade_ratio_b_bp 5000)
    Then a physical TradeConvoy vehicle spawns at the origin depot with cargo held in transit custody
    And upon physical arrival at the destination HQ both polities record positive integer treasury_minor delta
    And the Ledger invariant holds with per-owner zero-sum and book-to-lot inventory equality
    And pairwise standing between polity 0 and polity 1 increases via trade interdependence

  @slice-2 @tier-0 @tier-1 @tier-2 @AC-04 @AC-09
  Scenario: Road closure holds physical convoys and Raider ambush disrupts trade until cleared
    Given an active "Trade" treaty between Player (polity_id 0) and Lord "Baroness Vane" (polity_id 1)
    And a RaiderCamp (polity_id 99) is placed adjacent to the connecting highway
    When the connecting road segment is closed or damaged
    Then en-route convoys transition to "Held" without teleporting cargo until rerouted with escrow top-up
    When the road reopens and the RaiderCamp ambushes an unescorted TradeConvoy
    Then the convoy cargo is lost and destination treasury does not receive phantom payment
    When Player clears the RaiderCamp with standing ground forces
    Then periodic raid drain ceases immediately and neighboring Lord "Baroness Vane" gains +100 standing

  @slice-2 @tier-1 @tier-2 @AC-04 @AC-06
  Scenario: Physical supply interdiction starves an enemy FOB and halts reinforcements
    Given hostile Lord "Ironhand" (polity_id 3) has an active FOB with supply_level_bp 8000
    And a physical SupplyConvoy carrying "small_arms_ammo" and "heavy_ordnance" is en route from Ironhand MainHQ to the FOB
    When Player intercepts and destroys the SupplyConvoy mid-route
    And the FOB garrison engages in sustained combat
    Then the FOB supply_level_bp drops to 0
    And the FOB cannot rearm units or spawn replacements until a new physical SupplyConvoy delivers ordnance

  # ---------------------------------------------------------------------------
  # SLICE 3 — Tactile Land & Littoral Naval Warfare (Dino Feel, Continuous Rules)
  # ---------------------------------------------------------------------------

  @slice-3 @tier-1 @tier-2 @AC-06 @AC-12
  Scenario: Standing Infantry and Armor capture an enemy Auxiliary Base with morale and urban cover
    Given Player stations an Infantry platoon (sub_entity_count 8) and an Armor column at a Player Auxiliary Base
    And hostile Lord "Ironhand" defends a nearby Auxiliary Outpost with an Infantry garrison
    When Player orders Armor to suppress defenders and Infantry to execute "CaptureSite"
    Then Infantry takes reduced damage while in urban building cover
    And enemy garrison morale_bp drops below 2000 causing it to break and execute "RTB" rather than despawning
    And Infantry drives BaseSite capture_progress_bp to 10000 to capture the outpost intact

  @slice-3 @tier-1 @tier-2 @AC-04 @AC-07
  Scenario: On-map NavalBase dispatches LandingCraft across CS2 water tiles for amphibious assault
    Given hostile Lord "Ironhand" (polity_id 3) owns an operational NavalBase on deep water (depth >= 6.0 m)
    And Player owns an Auxiliary Coastal Base along a shoreline beachhead (slope < 15 deg)
    When Ironhand dispatches a Frigate escort and a LandingCraft carrying an embarked Infantry platoon
    Then the vessels navigate CS2 WaterSystem deep-water channels respecting hull draft limits
    And if Player coastal battery or Frigate sinks the LandingCraft mid-transit, the embarked Infantry unit is destroyed with zero orphaned entities
    And if the LandingCraft reaches the shoreline beachhead, it physically disembarks the Infantry platoon onto coastal terrain

  @slice-3 @tier-1 @tier-2 @tier-3 @AC-16 @AC-17
  Scenario: Continuous persistence after base capture and peace treaty (No Game-Over Screen)
    Given Player captures an enemy Auxiliary Coastal Base during an "ActiveConflict" with WarGoal "AnnexTile"
    When Player negotiates a "Peace" treaty enforcing WarGoal "AnnexTile" for the captured Coastal Base
    Then no match-end, victory, or map-reset screen is displayed
    And ownership of the Coastal Base and its tile permanently transfers to Player (polity_id 0)
    And the simulation continues uninterrupted with active treaties and standing garrisons intact
    And saving and reloading the ".cok" file passes strict KeyedSerializer validation with matching state checksum

  # ---------------------------------------------------------------------------
  # SLICE 4 — On-Map Airbases, Combined-Arms AI & Treaty Breach Accountability
  # ---------------------------------------------------------------------------

  @slice-4 @tier-1 @tier-2 @AC-07 @AC-08 @AC-19
  Scenario: Physical Airfield controls air sorties and faction-scoped IADS respects Neutral airspace
    Given Player operates an on-map Airfield with standing CAS and Fighter wings and supply_level_bp 10000
    And Neutral Lord "Baroness Vane" flies a Recon sortie near her border while hostile Lord "Ironhand" operates an Airfield and FOB SAM battery
    Then Player IADS radars track "Baroness Vane" aircraft but hold fire while DiplomaticState is "Cooperative"
    When Player orders a CAS sortie against Ironhand armor on a contested road and a SEAD/Strike sortie against Ironhand Airfield
    Then Player CAS engages Ironhand armor while Ironhand FOB SAM battery fires back and Player aircraft deploy countermeasures
    And when Ironhand Airfield reaches health_bp 0, Ironhand physically ceases launching new air sorties from that site
    And surviving Player aircraft execute "RTB" to Player Airfield and consume physical "air_munitions" and "fuel" to rearm

  @slice-4 @tier-1 @tier-3 @AC-17 @AC-23 @AC-24
  Scenario: Treaty breach triggers reputation penalty and 15-minute 3x continuous soak remains bounded
    Given Player has an active "NonAggression" treaty with Lord "Baroness Vane" (polity_id 1)
    And Player is simultaneously trading with polity 1, fighting a border war with Lord "Ironhand" (polity_id 3), and watching two AI Lords interact
    When Player breaches the "NonAggression" treaty by declaring war on polity 1
    Then a "TreatyBroken" event is emitted and Player suffers BREACH_REPUTATION_PENALTY (-500) and legitimacy loss
    When the living multi-polity map runs continuously for 15 minutes at 3x simulation speed
    Then memory allocations and entity counts remain bounded with zero unhandled ECS or Burst exceptions
    And a final save/load round-trip preserves exact Ledger zero-sum and all Polity, Site, Treaty, Convoy, and UnitGroup states
