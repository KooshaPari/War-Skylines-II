# WBS 3.3 Air Core - Deferred Scope

MVP delivered in `feat/civis-air` (clean-room, Unity-free, deterministic integer core):

- Physical Airfield registration and launch gating (type, owner, health, supply, FIFO fuel/munitions).
- Sortie FSM: ReadyOnPad, Takeoff, Ingress, OnStation, RTB, Landed, Rearming.
- CAP/CAS/SEAD/Strike/Recon missions with integer math and deterministic countermeasure roll.
- SAM batteries derived from physical FOB/Airfield sites, radar suppression and ammo use.
- Faction-scoped ROE/IADS using existing diplomacy/treaty state; neutral-by-default engagement.
- Carrier basing through `ICarrierDeck` only, no navy dependency.
- Ledger posting and FIFO inventory consumption on launch/rearm.
- Save/load round-trip with world checksum stability.
- Thin Mod bridge (`CivisAirSystem`) registered at GameSimulation, reflection-only vendor adapter.

Deferred beyond this MVP:

- Air-to-air CAP damage model against arbitrary air target selection; current CAP intercepts hostile aircraft in range using fixed damage.
- Multi-carrier dynamic deck routing and carrier movement integration beyond the ICarrierDeck snapshot.
- Air unit production, upkeep, reinforcement and airfield queue UI.
- Player-facing command UI for mission assignment, ROE overrides, and SAM site placement.
- Terrain-following radar/low-altitude profile visualization and combat UI overlays.
- Integration with navy lane's concrete carrier implementation beyond the interface contract.
- Mod game build verification (explicitly NOT_RUN here; requires Windows/CS2 toolchain).
- p1r Python scenario coverage for air (core C# tests cover deterministic behavior).
- Docs tests for air-specific BDD; existing docs suite remains green and unchanged.
