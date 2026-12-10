using System;

namespace Wsii.Civis.Core
{
    /// <summary>
    /// Reconciliation shim: main-slice CultureProfile statics layered over the canonical
    /// CultureProfile axes. Canonical CultureProfile remains authoritative.
    /// </summary>
    public static class CultureProfileSliceShim
    {
        public static int CulturalDistanceMilli(uint seedA, uint seedB)
        {
            if (seedA == seedB) return 0;
            return CultureProfile.FromSeed(seedA).DistanceMilliTo(CultureProfile.FromSeed(seedB));
        }

        public static int CulturePeaceBias(uint seedA, uint seedB)
        {
            int dist = CulturalDistanceMilli(seedA, seedB);
            return ((CivisConstants.MilliMax - dist) * 3000) / CivisConstants.MilliMax;
        }
    }
}
