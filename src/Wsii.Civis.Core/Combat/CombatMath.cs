using System;

namespace Wsii.Civis.Core
{
    /// <summary>
    /// Fixed-point ground position, in centimetres, for the WBS 3.1 land combat core.
    /// Every combat calculation uses integers only; floating point Vec3 values remain
    /// exclusively at the Unity/CS2 presentation boundary.
    /// </summary>
    public readonly struct CombatPoint : IEquatable<CombatPoint>
    {
        public readonly long XCm;
        public readonly long YCm;

        public CombatPoint(long xCm, long yCm)
        {
            XCm = xCm;
            YCm = yCm;
        }

        public static CombatPoint FromTile(TileCoord tile)
        {
            return new CombatPoint(
                (long)tile.X * CombatConstants.TileSizeCm,
                (long)tile.Y * CombatConstants.TileSizeCm);
        }

        public static CombatPoint operator +(CombatPoint a, CombatPoint b)
        {
            return new CombatPoint(a.XCm + b.XCm, a.YCm + b.YCm);
        }

        public static CombatPoint operator -(CombatPoint a, CombatPoint b)
        {
            return new CombatPoint(a.XCm - b.XCm, a.YCm - b.YCm);
        }

        public long SquaredDistanceTo(CombatPoint other)
        {
            long dx = XCm - other.XCm;
            long dy = YCm - other.YCm;
            return checked(dx * dx + dy * dy);
        }

        public bool Equals(CombatPoint other)
        {
            return XCm == other.XCm && YCm == other.YCm;
        }

        public override bool Equals(object obj)
        {
            return obj is CombatPoint other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                return ((int)XCm * 397) ^ (int)YCm;
            }
        }

        public override string ToString()
        {
            return "(" + XCm + "," + YCm + ")cm";
        }
    }

    /// <summary>
    /// Deterministic integer only helpers. All scaling is done with long arithmetic and a
    /// single floor at the end, which keeps net48 and net9.0 results bit-identical.
    /// </summary>
    public static class CombatMath
    {
        public static long Clamp(long value, long min, long max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        public static int ClampBp(int value)
        {
            return ContractMath.Clamp(value, 0, CivisConstants.BasisPointsMax);
        }

        /// <summary>Floor of sqrt(value) using the already proven integer-only core routine.</summary>
        public static long SqrtFloor(long value)
        {
            return CultureProfile.IntegerSqrt(value);
        }

        public static long DistanceCm(CombatPoint a, CombatPoint b)
        {
            return SqrtFloor(a.SquaredDistanceTo(b));
        }

        /// <summary>(value * numerator) / denominator with long intermediates and floor.</summary>
        public static long MulDiv(long value, long numerator, long denominator)
        {
            if (denominator == 0L)
            {
                throw new ArgumentException("CombatMath.MulDiv denominator must be non-zero.");
            }

            return checked(value * numerator) / denominator;
        }

        /// <summary>Integer basis-point scaling with a single floor.</summary>
        public static int ApplyBp(int value, int bp)
        {
            return (int)MulDiv(value, ContractMath.Clamp(bp, 0, CivisConstants.BasisPointsMax),
                CivisConstants.BasisPointsMax);
        }

        public static long ApplyBp(long value, int bp)
        {
            return MulDiv(value, ContractMath.Clamp(bp, 0, CivisConstants.BasisPointsMax),
                CivisConstants.BasisPointsMax);
        }

        /// <summary>Moves at most maxStepCm along the exact integer ray towards the target.</summary>
        public static CombatPoint AdvanceTowards(CombatPoint from, CombatPoint target, long maxStepCm)
        {
            if (maxStepCm <= 0L)
            {
                return from;
            }

            long dx = target.XCm - from.XCm;
            long dy = target.YCm - from.YCm;
            long dist = SqrtFloor(checked(dx * dx + dy * dy));
            if (dist == 0L || dist <= maxStepCm)
            {
                return target;
            }

            return new CombatPoint(
                from.XCm + MulDiv(dx, maxStepCm, dist),
                from.YCm + MulDiv(dy, maxStepCm, dist));
        }
    }

    /// <summary>
    /// Compile-time integer direction table (unit vector scaled by 10,000). No Math.Cos/Sin,
    /// no floating point, and no platform-dependent rounding enters steering or terrain fit.
    /// Index 0 = 0 degrees, increasing clockwise in integer degrees.
    /// </summary>
    public static class CombatDirections
    {
        public const int Scale = 10000;
        public const int Count = 24;
        public const int StepDegrees = 15;

        private static readonly int[] X = new int[Count]
        {
            10000, 9659, 8660, 7071, 5000, 2588, 0, -2588, -5000, -7071, -8660, -9659,
            -10000, -9659, -8660, -7071, -5000, -2588, 0, 2588, 5000, 7071, 8660, 9659
        };

        private static readonly int[] Y = new int[Count]
        {
            0, 2588, 5000, 7071, 8660, 9659, 10000, 9659, 8660, 7071, 5000, 2588,
            0, -2588, -5000, -7071, -8660, -9659, -10000, -9659, -8660, -7071, -5000, -2588
        };

        public static int Normalize(int index)
        {
            int i = index % Count;
            return i < 0 ? i + Count : i;
        }

        public static int XScaled(int index)
        {
            return X[Normalize(index)];
        }

        public static int YScaled(int index)
        {
            return Y[Normalize(index)];
        }

        public static CombatPoint Offset(int index, long distanceCm)
        {
            int i = Normalize(index);
            return new CombatPoint(
                CombatMath.MulDiv(distanceCm, X[i], Scale),
                CombatMath.MulDiv(distanceCm, Y[i], Scale));
        }

        /// <summary>Progress of a candidate heading towards a destination, scaled by 10,000.</summary>
        public static long ProgressMilli(int index, CombatPoint from, CombatPoint destination)
        {
            long dx = destination.XCm - from.XCm;
            long dy = destination.YCm - from.YCm;
            long dist = CombatMath.SqrtFloor(checked(dx * dx + dy * dy));
            if (dist == 0L)
            {
                return 0L;
            }

            long dot = checked(dx * XScaled(index) + dy * YScaled(index));
            return CombatMath.MulDiv(dot, CombatDirections.Scale, dist);
        }
    }
}
