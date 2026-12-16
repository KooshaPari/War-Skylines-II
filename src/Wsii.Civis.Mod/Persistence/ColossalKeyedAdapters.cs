using System;
using System.IO;
using Colossal.Serialization.Entities;
using Wsii.Civis.Core;

namespace Wsii.Civis.Mod.Persistence
{
    /// <summary>
    /// Non-boxing generic length-framed save/load bridge over Colossal IWriter/IReader
    /// backed by MemoryKeyedStream and KeyedCodec. Passing generic TWriter/TReader avoids
    /// boxing mutable struct readers/writers inside GameSystemBase.IDefaultSerializable.
    /// </summary>
    public static class ColossalFramedCodec
    {
        public const int MaxPayloadBytes = 64 * 1024 * 1024;

        public static void WriteFramed<TWriter>(TWriter writer, CivisWorldState state) where TWriter : IWriter
        {
            CivisWorldState effective = state ?? new CivisWorldState();
            using (var ms = new MemoryKeyedStream())
            {
                effective.Save(ms);
                byte[] bytes = ms.ToArray();
                writer.Write(bytes.Length);
                for (int i = 0; i < bytes.Length; i++)
                {
                    writer.Write(bytes[i]);
                }
            }
        }

        public static CivisWorldState ReadFramed<TReader>(TReader reader) where TReader : IReader
        {
            reader.Read(out int length);
            if (length <= 0 || length > MaxPayloadBytes)
            {
                throw new InvalidDataException("Invalid Civis framed payload length: " + length);
            }

            byte[] bytes = new byte[length];
            for (int i = 0; i < length; i++)
            {
                reader.Read(out bytes[i]);
            }

            using (var ms = new MemoryKeyedStream(bytes))
            {
                return CivisWorldState.Load(ms);
            }
        }
    }
}
