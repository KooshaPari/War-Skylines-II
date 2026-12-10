import React, { useMemo } from "react";
import { useValue } from "cs2/api";
import { CIVIS_TRIGGERS, invokeCivisTrigger, relations$ } from "../bindings";
import styles from "../styles/civis.module.css";

interface RelationRow {
  polity_lo: number;
  polity_hi: number;
  diplomatic_state: string;
  standing: number;
  border_tension_milli: number;
  treaty_count: number;
}

export const DiplomacyMatrix: React.FC = () => {
  const relationsRaw = useValue(relations$);

  const relations = useMemo<RelationRow[]>(() => {
    try {
      return JSON.parse(relationsRaw || "[]");
    } catch {
      return [];
    }
  }, [relationsRaw]);

  return (
    <div className={styles.section}>
      <div className={styles.sectionTitle}>On-Map Diplomacy Matrix ({relations.length} pairs)</div>
      {relations.length === 0 ? (
        <div className={styles.label}>No neighboring polities spawned yet.</div>
      ) : (
        relations.map((r) => (
          <div key={`${r.polity_lo}-${r.polity_hi}`} className={styles.row}>
            <span>
              ({r.polity_lo}, {r.polity_hi}) {r.diplomatic_state} | st:{r.standing} | ten:{r.border_tension_milli}
            </span>
            <div>
              <button
                type="button"
                className={styles.actionBtn}
                onClick={() =>
                  invokeCivisTrigger(CIVIS_TRIGGERS.ProposeTreaty, {
                    source_polity_id: r.polity_lo,
                    target_polity_id: r.polity_hi,
                    treaty_type: "Trade",
                  })
                }
              >
                Trade Pact
              </button>
              <button
                type="button"
                className={`${styles.actionBtn} ${styles.peaceBtn}`}
                onClick={() =>
                  invokeCivisTrigger(CIVIS_TRIGGERS.NegotiatePeace, {
                    source_polity_id: r.polity_lo,
                    target_polity_id: r.polity_hi,
                    war_goal_type: "None",
                  })
                }
              >
                Peace
              </button>
            </div>
          </div>
        ))
      )}
    </div>
  );
};
