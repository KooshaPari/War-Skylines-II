import React from "react";
import { ModRegistrar } from "cs2/modding";
import { useValue } from "cs2/api";
import { worldSummary$ } from "./bindings";
import { WorldBoxToolbar } from "./components/WorldBoxToolbar";
import { DiplomacyMatrix } from "./components/DiplomacyMatrix";
import { SupplyOverlayLegend } from "./components/SupplyOverlayLegend";
import styles from "./styles/civis.module.css";

const CivisOverlayPanel: React.FC = () => {
  const summaryRaw = useValue(worldSummary$);
  let tick = 0;
  try {
    const parsed = JSON.parse(summaryRaw || "{}");
    tick = Number(parsed.current_tick || 0);
  } catch {
    tick = 0;
  }

  return (
    <div className={styles.panel}>
      <div className={styles.header}>
        <span className={styles.title}>Civis Continuous Sandbox</span>
        <span className={styles.badge}>Tick {tick}</span>
      </div>
      <div className={styles.scrollArea}>
        <WorldBoxToolbar />
        <SupplyOverlayLegend />
        <DiplomacyMatrix />
      </div>
    </div>
  );
};

const register: ModRegistrar = (moduleRegistry) => {
  moduleRegistry.append("GameTopLeft", CivisOverlayPanel);
};

export default register;
