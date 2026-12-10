using System;
using System.Collections.Generic;

namespace Wsii.Civis.Core
{
    /// <summary>
    /// Integer minor-unit money helpers ported verbatim from p1r/p1r/money.py.
    /// No floats in the accounting path.
    /// </summary>
    public static class CivisMoney
    {
        public const int MinorPerCredit = CivisConstants.MinorPerCredit;
        public const int BasisPoints = CivisConstants.BasisPointsMax;

        public static long ToMinor(long credits)
        {
            return checked(credits * MinorPerCredit);
        }

        public static string FormatCredits(long minor)
        {
            string sign = minor < 0 ? "-" : string.Empty;
            long abs = Math.Abs(minor);
            long whole = abs / MinorPerCredit;
            long part = abs % MinorPerCredit;
            return sign + whole.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + "." + part.ToString("00", System.Globalization.CultureInfo.InvariantCulture);
        }

        public static long ApplyBp(long amountMinor, int bp)
        {
            return checked(amountMinor * bp) / BasisPoints;
        }

        public static long CeilBp(long amountMinor, int bp)
        {
            return checked((checked(amountMinor * bp) + BasisPoints - 1) / BasisPoints);
        }

        public static int WorkPointsForPower(int powerServiceBp, int fullPowerWorkPerTick = 100)
        {
            return checked(fullPowerWorkPerTick * powerServiceBp) / BasisPoints;
        }
    }

    /// <summary>
    /// Storage-class slot family mapping from p1r/inventory.py CLASS_SLOT.
    /// Unknown classes map to an empty family and are never assigned to a shared slot.
    /// </summary>
    public static class CivisStorageClass
    {
        public const string Dry = "dry";
        public const string Fuel = "fuel";
        public const string Chemical = "chemical";
        public const string Controlled = "controlled";
        public const string Cold = "cold";

        public static string SlotFamily(string storageClass)
        {
            switch (storageClass)
            {
                case "dry":
                case "electronics":
                case "construction":
                case "heavy":
                case "salvage":
                    return Dry;
                case "fuel":
                    return Fuel;
                case "segregated chemical":
                case "chemical":
                    return Chemical;
                case "controlled":
                    return Controlled;
                case "cold":
                    return Cold;
                default:
                    return string.Empty;
            }
        }
    }

    public sealed class GoodDefinition
    {
        public readonly string Id;
        public readonly int MassKg;
        public readonly string StorageClass;
        public readonly long BasePriceMinor;

        public GoodDefinition(string id, int massKg, string storageClass, long basePriceMinor)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                throw new ArgumentException("Good id must be non-empty.", nameof(id));
            }
            if (massKg < 0)
            {
                throw new ArgumentException("Good mass must be non-negative.", nameof(massKg));
            }
            if (basePriceMinor < 0)
            {
                throw new ArgumentException("Good price must be non-negative.", nameof(basePriceMinor));
            }

            Id = id;
            MassKg = massKg;
            StorageClass = storageClass ?? string.Empty;
            BasePriceMinor = basePriceMinor;
        }
    }

    /// <summary>
    /// Immutable goods catalog; the Civis MVP subset of p1r/P1_PROFILE.json with the
    /// canonical integer mass/kg, price and storage class of every ported good.
    /// </summary>
    public sealed class CivisGoodsCatalog
    {
        private readonly Dictionary<string, GoodDefinition> _goods =
            new Dictionary<string, GoodDefinition>(StringComparer.Ordinal);

        public CivisGoodsCatalog()
        {
            Add("food", 100, "dry", 200);                              // p1r: food
            Add("fuel", 8, "fuel", 500);                               // p1r: fuel
            Add("medicine", 10, "cold", 2000);                         // p1r: medicine
            Add("construction_materials", 100, "construction", 1000);  // p1r: concrete
            Add("electrical_parts", 100, "dry", 8000);                 // p1r: electrical_parts
            Add("industrial_goods", 100, "heavy", 30000);              // p1r: transformer
            Add("small_arms_ammo", 20, "controlled", 2500);            // p1r: ammunition
            Add("heavy_ordnance", 700, "heavy", 30000);                // p1r: transformer mass/price
            Add("air_munitions", 50, "electronics", 9000);             // p1r: telecom_spares mass/price
        }

        public void Add(string id, int massKg, string storageClass, long basePriceMinor)
        {
            _goods[id] = new GoodDefinition(id, massKg, storageClass, basePriceMinor);
        }

        public bool Contains(string resourceId)
        {
            return !string.IsNullOrEmpty(resourceId) && _goods.ContainsKey(resourceId);
        }

        public GoodDefinition Get(string resourceId)
        {
            if (!_goods.TryGetValue(resourceId ?? string.Empty, out var good))
            {
                throw new InventoryException("unknown resource " + (resourceId ?? "<null>"));
            }
            return good;
        }

        public static CivisGoodsCatalog CreateDefault()
        {
            return new CivisGoodsCatalog();
        }
    }
}
