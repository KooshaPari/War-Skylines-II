import React, { useMemo, useState } from "react";
import { useValue } from "cs2/api";
import {
  CIVIS_TRIGGERS,
  findItAvailable$,
  godToolbarState$,
  invokeCivisTrigger,
  polities$,
  prefabCatalog$,
} from "../bindings";
import styles from "../styles/civis.module.css";

interface PolitySummary {
  polity_id: number;
  name: string;
  polity_type: string;
  treasury_minor: number;
  aggression_bp: number;
  flags_mask: number;
  tile_count: number;
}

interface PrefabEntry {
  prefab_id: string;
  display_name: string;
  category: string;
}

const FLAG_AI_ENABLED = 1;
const FLAG_INFINITE_SUPPLY = 2;
const FLAG_DIPLOMACY_LOCKED = 4;
const FLAG_TRADE_ENABLED = 16;

export const WorldBoxToolbar: React.FC = () => {
  const politiesRaw = useValue(polities$);
  const toolbarRaw = useValue(godToolbarState$);
  const findItAvailable = useValue(findItAvailable$);
  const catalogRaw = useValue(prefabCatalog$);

  const polities = useMemo<PolitySummary[]>(() => {
    try {
      return JSON.parse(politiesRaw || "[]");
    } catch {
      return [];
    }
  }, [politiesRaw]);

  const catalog = useMemo<PrefabEntry[]>(() => {
    try {
      return JSON.parse(catalogRaw || "[]");
    } catch {
      return [];
    }
  }, [catalogRaw]);

  const toolbarMeta = useMemo<{ revision?: number; world_size_meters?: number }>(() => {
    try {
      return JSON.parse(toolbarRaw || "{}");
    } catch {
      return {};
    }
  }, [toolbarRaw]);

  const [sourcePolity, setSourcePolity] = useState<number>(1);
  const [targetPolity, setTargetPolity] = useState<number>(0);
  const [tileX, setTileX] = useState<number>(4);
  const [tileY, setTileY] = useState<number>(4);
  const [selectedPrefab, setSelectedPrefab] = useState<string>("cs2:CityHall01");
  const [aggressionBp, setAggressionBp] = useState<number>(3000);

  const activePolity = polities.find((p) => p.polity_id === sourcePolity);
  const activeFlags = activePolity ? activePolity.flags_mask : FLAG_AI_ENABLED | FLAG_TRADE_ENABLED;

  const toggleFlag = (bit: number): void => {
    const nextMask = (activeFlags & bit) !== 0 ? activeFlags & ~bit : activeFlags | bit;
    invokeCivisTrigger(CIVIS_TRIGGERS.SetPolityFlags, {
      source_polity_id: sourcePolity,
      flags_mask: nextMask,
      aggression_bp: aggressionBp,
    });
  };

  return (
    <div className={styles.section}>
      <div className={styles.sectionTitle}>
        WorldBox God Sandbox (Map {toolbarMeta.world_size_meters ?? 14336}m)
      </div>

      <div className={styles.controlGroup}>
        <span className={styles.label}>Source Polity</span>
        <select
          className={styles.selectInput}
          value={sourcePolity}
          onChange={(e) => setSourcePolity(Number(e.target.value))}
        >
          {polities.map((p) => (
            <option key={p.polity_id} value={p.polity_id}>
              #{p.polity_id} {p.name} ({p.polity_type})
            </option>
          ))}
        </select>
      </div>

      <div className={styles.controlGroup}>
        <span className={styles.label}>Target Polity</span>
        <select
          className={styles.selectInput}
          value={targetPolity}
          onChange={(e) => setTargetPolity(Number(e.target.value))}
        >
          {polities.map((p) => (
            <option key={p.polity_id} value={p.polity_id}>
              #{p.polity_id} {p.name}
            </option>
          ))}
        </select>
      </div>

      <div className={styles.controlGroup}>
        <span className={styles.label}>Tile (X / Y)</span>
        <input
          className={styles.selectInput}
          type="number"
          value={tileX}
          onChange={(e) => setTileX(Number(e.target.value))}
        />
        <input
          className={styles.selectInput}
          type="number"
          value={tileY}
          onChange={(e) => setTileY(Number(e.target.value))}
        />
      </div>

      <div className={styles.controlGroup}>
        <span className={styles.label}>Prefab ({findItAvailable ? "Find It Active" : "Fallback Catalog"})</span>
        <select
          className={styles.selectInput}
          value={selectedPrefab}
          onChange={(e) => setSelectedPrefab(e.target.value)}
        >
          {catalog.map((item) => (
            <option key={item.prefab_id} value={item.prefab_id}>
              {item.display_name} [{item.category}]
            </option>
          ))}
        </select>
      </div>

      <div className={styles.buttonRow}>
        <button
          type="button"
          className={styles.actionBtn}
          onClick={() =>
            invokeCivisTrigger(CIVIS_TRIGGERS.SpawnPolity, {
              polity_type: "Lord",
              tile_x: tileX,
              tile_y: tileY,
              prefab_id: selectedPrefab,
              aggression_bp: aggressionBp,
            })
          }
        >
          Spawn Neutral Lord
        </button>
        <button
          type="button"
          className={styles.actionBtn}
          onClick={() =>
            invokeCivisTrigger(CIVIS_TRIGGERS.PlaceBaseSite, {
              source_polity_id: sourcePolity,
              site_type: "AuxBase",
              tile_x: tileX,
              tile_y: tileY,
              prefab_id: selectedPrefab,
            })
          }
        >
          Place Aux Base
        </button>
        <button
          type="button"
          className={styles.actionBtn}
          onClick={() =>
            invokeCivisTrigger(CIVIS_TRIGGERS.PaintTile, {
              target_polity_id: targetPolity,
              tile_x: tileX,
              tile_y: tileY,
            })
          }
        >
          Paint Tile
        </button>
        <button
          type="button"
          className={styles.actionBtn}
          onClick={() =>
            invokeCivisTrigger(CIVIS_TRIGGERS.OpenFindItPicker, {
              prefab_id: selectedPrefab,
            })
          }
        >
          {findItAvailable ? "Open Find It Picker" : "Use Built-in Catalog"}
        </button>
      </div>

      <div className={styles.buttonRow}>
        <button
          type="button"
          className={`${styles.actionBtn} ${styles.dangerBtn}`}
          onClick={() =>
            invokeCivisTrigger(CIVIS_TRIGGERS.WhisperOfWar, {
              source_polity_id: sourcePolity,
              target_polity_id: targetPolity,
              war_goal_type: "AnnexTile",
            })
          }
        >
          Whisper of War
        </button>
        <button
          type="button"
          className={`${styles.actionBtn} ${styles.peaceBtn}`}
          onClick={() =>
            invokeCivisTrigger(CIVIS_TRIGGERS.ForcePeace, {
              source_polity_id: sourcePolity,
              target_polity_id: targetPolity,
            })
          }
        >
          Force Peace
        </button>
        <button
          type="button"
          className={`${styles.actionBtn} ${styles.dangerBtn}`}
          onClick={() =>
            invokeCivisTrigger(CIVIS_TRIGGERS.TriggerRebellion, {
              site_id: 301,
            })
          }
        >
          Trigger Rebellion
        </button>
      </div>

      <div className={styles.controlGroup}>
        <span className={styles.label}>Aggression {aggressionBp} bp</span>
        <input
          className={styles.rangeInput}
          type="range"
          min={0}
          max={10000}
          step={250}
          value={aggressionBp}
          onChange={(e) => {
            const val = Number(e.target.value);
            setAggressionBp(val);
            invokeCivisTrigger(CIVIS_TRIGGERS.SetPolityFlags, {
              source_polity_id: sourcePolity,
              flags_mask: activeFlags,
              aggression_bp: val,
            });
          }}
        />
      </div>

      <div className={styles.buttonRow}>
        <button type="button" className={styles.actionBtn} onClick={() => toggleFlag(FLAG_AI_ENABLED)}>
          AI: {(activeFlags & FLAG_AI_ENABLED) !== 0 ? "ON" : "PAUSED"}
        </button>
        <button type="button" className={styles.actionBtn} onClick={() => toggleFlag(FLAG_INFINITE_SUPPLY)}>
          Infinite Supply: {(activeFlags & FLAG_INFINITE_SUPPLY) !== 0 ? "ON" : "OFF"}
        </button>
        <button type="button" className={styles.actionBtn} onClick={() => toggleFlag(FLAG_DIPLOMACY_LOCKED)}>
          Diplo Lock: {(activeFlags & FLAG_DIPLOMACY_LOCKED) !== 0 ? "LOCKED" : "AUTO"}
        </button>
      </div>
    </div>
  );
};
