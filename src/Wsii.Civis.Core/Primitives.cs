using System;

namespace Wsii.Civis.Core
{
    public static class CivisConstants
    {
        public const int SaveFormatVersion = 1;
        public const string RootVersionKey = "__civis_save_format_version";
        public const int BasisPointsMax = 10000;
        public const int MilliMax = 1000;
        public const int MinorPerCredit = 100;
        public const int StandingMin = -1000;
        public const int StandingMax = 1000;
        public const int BreachReputationPenalty = -500;

        // WBS 2.1: deterministic 4-signal diplomacy cadence thresholds (all integer).
        public const int DiplomacyCadenceTicks = 240; // 1 in-game day at 4 ticks/minute
        public const int MaxTensionDeltaPerCadenceMilli = 1000;
        public const int TensionPerBorderEdgeMilli = 20;
        public const int TensionPerUnitNearBorderMilli = 45;
        public const int TensionPerFortNearBorderMilli = 60;
        public const int OpenBordersTensionReliefMilli = 80;
        public const int TensionDecayPerCadenceMilli = 20;
        public const int TradeVolumeMinorPerStandingPoint = 100000;
        public const int MaxTradeStandingBonus = 30;
        public const int StandingPerSharedEnemy = 10;
        public const int MaxSharedEnemyStandingBonus = 40;
        public const int MaxPeaceThresholdBiasBp = 3000;
        public const int StrainedTensionMilli = 200;
        public const int SanctionTensionMilli = 500;
        public const int EscalationTensionBaseMilli = 800;
        public const int EscalationTensionFloorMilli = 500;
        public const int GlobalBreachStandingPenalty = -100;

        public const int MoraleBreakThresholdBp = 2000;
        public const int MaxFieldsPerBlock = 4096;
        public const int MaxBufferElements = 100000;
        public const float VanillaWorldSizeMeters = 14336f;
    }

    public static class ContractMath
    {
        public static int Clamp(int value, int min, int max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        public static long Clamp(long value, long min, long max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }
    }

    public readonly struct PolityPair : IEquatable<PolityPair>, IComparable<PolityPair>
    {
        public readonly uint Lo;
        public readonly uint Hi;

        public PolityPair(uint a, uint b)
        {
            if (a == b)
            {
                throw new ArgumentException("PolityPair requires two distinct polity IDs.");
            }

            if (a < b)
            {
                Lo = a;
                Hi = b;
            }
            else
            {
                Lo = b;
                Hi = a;
            }
        }

        public bool Contains(uint polityId)
        {
            return Lo == polityId || Hi == polityId;
        }

        public bool Equals(PolityPair other)
        {
            return Lo == other.Lo && Hi == other.Hi;
        }

        public override bool Equals(object obj)
        {
            return obj is PolityPair other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                return ((int)Lo * 397) ^ (int)Hi;
            }
        }

        public int CompareTo(PolityPair other)
        {
            int cmp = Lo.CompareTo(other.Lo);
            return cmp != 0 ? cmp : Hi.CompareTo(other.Hi);
        }

        public override string ToString()
        {
            return "(" + Lo + "," + Hi + ")";
        }
    }

    public enum PolityType : byte
    {
        Player = 0,
        Lord = 1,
        LocalFaction = 2,
        Raider = 3
    }

    [Flags]
    public enum PolityFlags : ushort
    {
        None = 0,
        AiEnabled = 1 << 0,
        InfiniteSupply = 1 << 1,
        DiplomacyLocked = 1 << 2,
        Invulnerable = 1 << 3,
        TradeEnabled = 1 << 4
    }

    public enum SiteType : byte
    {
        MainHQ = 0,
        AuxBase = 1,
        FOB = 2,
        Port = 3,
        NavalBase = 4,
        Airfield = 5,
        SupplyDepot = 6,
        Fort = 7,
        RaiderCamp = 8
    }

    public enum Domain : byte
    {
        Land = 0,
        Sea = 1,
        Air = 2
    }

    public enum UnitClass : byte
    {
        Infantry = 0,
        Armor = 1,
        Artillery = 2,
        PatrolCraft = 3,
        Frigate = 4,
        Carrier = 5,
        LandingCraft = 6,
        Fighter = 7,
        CAS = 8,
        SEAD = 9,
        Bomber = 10,
        Recon = 11
    }

    public enum UnitOrder : byte
    {
        Hold = 0,
        Patrol = 1,
        AttackMove = 2,
        CaptureSite = 3,
        EscortConvoy = 4,
        Bombard = 5,
        AmphibiousAssault = 6,
        CAP = 7,
        CAS = 8,
        SEAD = 9,
        Strike = 10,
        Recon = 11,
        RTB = 12
    }

    public enum DiplomaticState : byte
    {
        Cooperative = 0,
        Strained = 1,
        Sanctioned = 2,
        Escalating = 3,
        ActiveConflict = 4,
        Deescalating = 5,
        ColdWar = 6,
        Alliance = 7
    }

    public static class DiplomaticStateRules
    {
        public static int TradeAvailabilityMilli(DiplomaticState state)
        {
            switch (state)
            {
                case DiplomaticState.Cooperative: return 1000;
                case DiplomaticState.Strained: return 750;
                case DiplomaticState.Sanctioned: return 150;
                case DiplomaticState.Escalating: return 50;
                case DiplomaticState.ActiveConflict: return 0;
                case DiplomaticState.Deescalating: return 400;
                case DiplomaticState.ColdWar: return 100;
                case DiplomaticState.Alliance: return 1200;
                default: return 0;
            }
        }

        public static bool HoldsFire(DiplomaticState state)
        {
            return state == DiplomaticState.Cooperative
                || state == DiplomaticState.Strained
                || state == DiplomaticState.Deescalating
                || state == DiplomaticState.Alliance;
        }
    }

    public enum TreatyType : byte
    {
        Peace = 0,
        Trade = 1,
        OpenBorders = 2,
        Airspace = 3,
        NonAggression = 4,
        DefensivePact = 5,
        Alliance = 6,
        Tribute = 7,
        Vassalage = 8
    }

    public enum TreatyStatus : byte
    {
        Proposed = 0,
        Active = 1,
        Broken = 2,
        Expired = 3
    }

    public enum CasusBelli : byte
    {
        None = 0,
        TerritorialDispute = 1,
        SanctionBreakthrough = 2,
        AllyDefense = 3,
        ResourceCorridorSeizure = 4,
        ProxyConflict = 5,
        RetaliationStrike = 6,
        GodIntervention = 7
    }

    public enum WarGoalType : byte
    {
        None = 0,
        AnnexTile = 1,
        DestroyHQ = 2,
        DemilitarizeSite = 3,
        Vassalize = 4,
        ClearRaiders = 5
    }

    public readonly struct TileCoord : IEquatable<TileCoord>, IComparable<TileCoord>
    {
        public readonly int X;
        public readonly int Y;

        public TileCoord(int x, int y)
        {
            X = x;
            Y = y;
        }

        public bool Equals(TileCoord other)
        {
            return X == other.X && Y == other.Y;
        }

        public override bool Equals(object obj)
        {
            return obj is TileCoord other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                return (X * 397) ^ Y;
            }
        }

        public int CompareTo(TileCoord other)
        {
            int cmp = X.CompareTo(other.X);
            return cmp != 0 ? cmp : Y.CompareTo(other.Y);
        }

        public override string ToString()
        {
            return "(" + X + "," + Y + ")";
        }
    }

    public readonly struct Vec3 : IEquatable<Vec3>
    {
        public readonly float X;
        public readonly float Y;
        public readonly float Z;

        public Vec3(float x, float y, float z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public bool Equals(Vec3 other)
        {
            return X.Equals(other.X) && Y.Equals(other.Y) && Z.Equals(other.Z);
        }

        public override bool Equals(object obj)
        {
            return obj is Vec3 other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = X.GetHashCode();
                hash = (hash * 397) ^ Y.GetHashCode();
                hash = (hash * 397) ^ Z.GetHashCode();
                return hash;
            }
        }
    }
}
