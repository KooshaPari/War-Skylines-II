using System;

namespace Wsii.Civis.Core
{
    /// <summary>
    /// Result of a 4-point terrain plane fit. HeightCm is the fitted centre height,
    /// SlopeBp is the integer gradient in basis points, and ContactErrorsCm are the signed
    /// deviations used by the Mod layer to orient a vehicle mesh against the CS2 heightmap.
    /// </summary>
    public readonly struct TerrainFitResult
    {
        public readonly long HeightCm;
        public readonly int SlopeBp;
        public readonly long MinContactCm;
        public readonly long MaxContactCm;
        public readonly bool AllContactsValid;

        public TerrainFitResult(long heightCm, int slopeBp, long minCm, long maxCm, bool valid)
        {
            HeightCm = heightCm;
            SlopeBp = ContractMath.Clamp(slopeBp, 0, CivisConstants.BasisPointsMax);
            MinContactCm = minCm;
            MaxContactCm = maxCm;
            AllContactsValid = valid;
        }
    }

    /// <summary>One sampled contact point of a 4-wheel/track hull footprint.</summary>
    public readonly struct TerrainContact
    {
        public readonly CombatPoint Point;
        public readonly long SampledHeightCm;
        public readonly bool Valid;

        public TerrainContact(CombatPoint point, long sampledHeightCm, bool valid)
        {
            Point = point;
            SampledHeightCm = sampledHeightCm;
            Valid = valid;
        }
    }

    /// <summary>
    /// Clean-room 4-point terrain fit. Sample four rotated hull corners against an integer
    /// height field, fit the centre as the exact integer average, and derive a bounded slope
    /// from the max height spread over the hull half-length. No floats or A* are involved.
    /// </summary>
    public static class GroundFit
    {
        public const int ContactCount = CombatConstants.TerrainFitSamples;

        public static TerrainContact[] Sample(CombatPoint centre, int headingIndex,
            long halfLengthCm, long halfWidthCm, ITerrainHeightField terrain)
        {
            if (terrain == null)
            {
                throw new ArgumentNullException(nameof(terrain));
            }
            if (halfLengthCm <= 0L || halfWidthCm <= 0L)
            {
                throw new ArgumentException("Terrain fit footprint must be positive.");
            }

            CombatPoint forward = CombatDirections.Offset(headingIndex, halfLengthCm);
            CombatPoint right = CombatDirections.Offset(CombatDirections.Normalize(headingIndex + 6), halfWidthCm);
            CombatPoint[] corners = new CombatPoint[ContactCount]
            {
                centre + forward + right,
                centre + forward - right,
                centre - forward + right,
                centre - forward - right
            };

            var contacts = new TerrainContact[ContactCount];
            for (int i = 0; i < ContactCount; i++)
            {
                long h = terrain.HeightCm(corners[i]);
                contacts[i] = new TerrainContact(corners[i], h, true);
            }

            return contacts;
        }

        public static TerrainFitResult Fit(TerrainContact[] contacts, long halfLengthCm)
        {
            if (contacts == null || contacts.Length != ContactCount)
            {
                throw new ArgumentException("Terrain fit requires exactly four contacts.");
            }
            if (halfLengthCm <= 0L)
            {
                throw new ArgumentException("Terrain fit footprint must be positive.");
            }

            long sum = 0L;
            long min = long.MaxValue;
            long max = long.MinValue;
            bool allValid = true;
            for (int i = 0; i < contacts.Length; i++)
            {
                sum += contacts[i].SampledHeightCm;
                min = Math.Min(min, contacts[i].SampledHeightCm);
                max = Math.Max(max, contacts[i].SampledHeightCm);
                allValid &= contacts[i].Valid;
            }

            long centreHeight = sum / ContactCount;
            long spread = Math.Max(0L, max - min);
            int slopeBp = (int)CombatMath.Clamp(
                CombatMath.MulDiv(spread, CivisConstants.BasisPointsMax, halfLengthCm * 2L),
                0L, CivisConstants.BasisPointsMax);

            return new TerrainFitResult(centreHeight, slopeBp, min, max, allValid);
        }

        public static TerrainFitResult FitAt(CombatPoint centre, int headingIndex,
            long halfLengthCm, long halfWidthCm, ITerrainHeightField terrain)
        {
            return Fit(Sample(centre, headingIndex, halfLengthCm, halfWidthCm, terrain), halfLengthCm);
        }
    }

    /// <summary>Outcome of one zero-A* ray-fan steering decision.</summary>
    public readonly struct DirectDriveResult
    {
        public readonly CombatPoint Position;
        public readonly int HeadingIndex;
        public readonly bool Detoured;
        public readonly long SelectedProgressMilli;
        public readonly long SlopeBp;

        public DirectDriveResult(CombatPoint position, int headingIndex, bool detoured,
            long selectedProgressMilli, long slopeBp)
        {
            Position = position;
            HeadingIndex = headingIndex;
            Detoured = detoured;
            SelectedProgressMilli = selectedProgressMilli;
            SlopeBp = slopeBp;
        }
    }

    /// <summary>
    /// Zero-A* direct-drive controller. For a 15..110 degree detour fan the controller scores
    /// candidate rays by (a) progress towards the destination, (b) terrain slope under the
    /// 4-point hull fit, and (c) a deterministic tie-break by ray index. No heap, no path
    /// graph, no random numbers: identical inputs always produce an identical next position.
    /// </summary>
    public sealed class GroundDirectDriveController
    {
        private readonly ITerrainHeightField _terrain;
        private readonly long _halfLengthCm;
        private readonly long _halfWidthCm;
        private readonly int _maxSlopeBp;

        public GroundDirectDriveController(ITerrainHeightField terrain,
            long halfLengthCm = 300L, long halfWidthCm = 180L, int maxSlopeBp = 6000)
        {
            _terrain = terrain ?? throw new ArgumentNullException(nameof(terrain));
            _halfLengthCm = halfLengthCm;
            _halfWidthCm = halfWidthCm;
            _maxSlopeBp = ContractMath.Clamp(maxSlopeBp, 0, CivisConstants.BasisPointsMax);
        }

        public DirectDriveResult Step(CombatPoint position, int headingIndex,
            CombatPoint destination, long stepCm)
        {
            long distance = CombatMath.DistanceCm(position, destination);
            if (distance == 0L || stepCm <= 0L)
            {
                return new DirectDriveResult(position, headingIndex, false, 0L, 0L);
            }

            int bestIndex = -1;
            long bestScore = long.MinValue;
            long bestProgress = 0L;
            long bestSlope = 0L;
            bool detoured = false;

            for (int offset = -CombatConstants.DetourMaxDegrees / CombatDirections.StepDegrees;
                offset <= CombatConstants.DetourMaxDegrees / CombatDirections.StepDegrees;
                offset++)
            {
                int degrees = offset * CombatDirections.StepDegrees;
                if (degrees < -CombatConstants.DetourMaxDegrees || degrees > CombatConstants.DetourMaxDegrees)
                {
                    continue;
                }

                int candidate = CombatDirections.Normalize(headingIndex + offset);
                CombatPoint probe = position + CombatDirections.Offset(candidate,
                    Math.Min(CombatConstants.RayLengthCm, Math.Max(stepCm, distance)));
                TerrainFitResult fit = GroundFit.FitAt(probe, candidate, _halfLengthCm, _halfWidthCm, _terrain);

                long progress = CombatDirections.ProgressMilli(candidate, position, destination);
                if (fit.SlopeBp > _maxSlopeBp)
                {
                    progress = progress / 2L; // steep terrain is traversable but heavily penalised
                }

                long score = progress * (CivisConstants.BasisPointsMax - fit.SlopeBp)
                    + (CombatDirections.Count - Math.Abs(offset)); // deterministic integer tie-break
                if (score > bestScore)
                {
                    bestScore = score;
                    bestIndex = candidate;
                    bestProgress = progress;
                    bestSlope = fit.SlopeBp;
                    detoured = degrees != 0;
                }
            }

            if (bestIndex < 0)
            {
                return new DirectDriveResult(position, headingIndex, false, 0L, 0L);
            }

            CombatPoint next = CombatMath.AdvanceTowards(position,
                position + CombatDirections.Offset(bestIndex, stepCm), stepCm);
            return new DirectDriveResult(next, bestIndex, detoured, bestProgress, bestSlope);
        }
    }
}
