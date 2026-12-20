import React, { useMemo } from "react";
import { useValue } from "cs2/api";
import { supplyOverlay$ } from "../bindings";
import styles from "../styles/civis.module.css";

interface SiteOverlayItem {
  site_id: number;
  owner_polity_id: number;
  site_type: string;
  tile_x: number;
  tile_y: number;
  health_bp: number;
  supply_level_bp: number;
  operational: boolean;
}

interface SupplyOverlayPayload {
  world_size_meters?: number;
  grid_dimension?: number;
  active_convoys?: number;
  sites?: SiteOverlayItem[];
}

export const SupplyOverlayLegend: React.FC = () => {
  const raw = useValue(supplyOverlay$);
  const overlay = useMemo<SupplyOverlayPayload>(() => {
    try {
      return JSON.parse(raw || "{}");
    } catch {
      return {};
    }
  }, [raw]);

  const sites = overlay.sites ?? [];
  const kmScale = Math.round((overlay.world_size_meters ?? 14336) / 1000);
  const activeConvoys = overlay.active_convoys ?? 0;

  return (
    <div className={styles.section}>
      <div className={styles.sectionTitle}>
        MapExt2 Logistics Overlay ({kmScale}km | Convoys {activeConvoys})
      </div>
      {sites.slice(0, 6).map((site) => {
        const supplyPct = Math.max(0, Math.min(100, Math.round(site.supply_level_bp / 100)));
        return (
          <div key={site.site_id} className={styles.row}>
            <span>
              #{site.site_id} {site.site_type} (P{site.owner_polity_id} @ {site.tile_x},{site.tile_y})
            </span>
            <span className={site.operational ? styles.statusOk : styles.statusStarved}>
              {supplyPct}%
            </span>
            <div className={styles.supplyBarTrack}>
              <div className={styles.supplyBarFill} style={{ width: `${supplyPct}%` }} />
            </div>
          </div>
        );
      })}
    </div>
  );
};
