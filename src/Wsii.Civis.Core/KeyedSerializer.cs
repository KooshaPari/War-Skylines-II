using System;
using System.IO;

namespace Wsii.Civis.Core
{
    /// <summary>
    /// Keyed serializer facade over the core keyed codec (IKeyedWriter/IKeyedReader).
    /// StrictTagMismatch is the existing AsyncLocal test-only switch. Unknown keys are
    /// skipped in production for forward compatibility; StrictUnknownKeys makes round-trip
    /// unit tests fail loudly on field drift.
    /// </summary>
    public static class KeyedSerializer
    {
        public static void WriteWorld(CivisWorldState world, IKeyedWriter writer)
        {
            if (world == null)
            {
                throw new ArgumentNullException(nameof(world), "world is null.");
            }

            if (writer == null)
            {
                throw new ArgumentNullException(nameof(writer));
            }

            world.Save(writer);
        }

        public static CivisWorldState ReadWorld(IKeyedReader reader)
        {
            if (reader == null)
            {
                throw new ArgumentNullException(nameof(reader));
            }

            return CivisWorldState.Load(reader);
        }

        public static string WorldChecksum(CivisWorldState world)
        {
            if (world == null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            return world.ComputeStateChecksum();
        }

        public static bool ChecksumsMatch(string before, string after)
        {
            return string.Equals(before, after, StringComparison.Ordinal);
        }

        /// <summary>
        /// Strict round trip used by save/load unit tests: tag drift and unknown fields throw.
        /// Restores both strict flags to their prior values in all cases.
        /// </summary>
        public static string StrictRoundTripChecksum(CivisWorldState world)
        {
            bool prevTagStrict = KeyedCodec.StrictTagMismatch;
            bool prevUnknownStrict = KeyedCodec.StrictUnknownKeys;
            try
            {
                KeyedCodec.StrictTagMismatch = true;
                KeyedCodec.StrictUnknownKeys = true;
                using (var stream = new MemoryKeyedStream())
                {
                    WriteWorld(world, stream);
                    stream.ResetForRead();
                    CivisWorldState restored = ReadWorld(stream);
                    return WorldChecksum(restored);
                }
            }
            finally
            {
                KeyedCodec.StrictTagMismatch = prevTagStrict;
                KeyedCodec.StrictUnknownKeys = prevUnknownStrict;
            }
        }
    }
}
