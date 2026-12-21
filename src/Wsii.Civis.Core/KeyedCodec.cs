using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

namespace Wsii.Civis.Core
{
    public enum KeyedTypeTag : byte
    {
        Bool = 1,
        Byte = 2,
        Int32 = 3,
        UInt32 = 4,
        Int64 = 5,
        Float32 = 6,
        String = 7,
        Block = 8
    }

    public interface IKeyedWriter
    {
        void Write(bool value);
        void Write(byte value);
        void Write(int value);
        void Write(uint value);
        void Write(long value);
        void Write(float value);
        void Write(string value);
    }

    public interface IKeyedReader
    {
        void Read(out bool value);
        void Read(out byte value);
        void Read(out int value);
        void Read(out uint value);
        void Read(out long value);
        void Read(out float value);
        void Read(out string value);
    }

    public static class KeyedCodec
    {
        private static readonly AsyncLocal<bool> StrictFlag = new AsyncLocal<bool>();
        private static readonly AsyncLocal<bool> UnknownKeysStrictFlag = new AsyncLocal<bool>();

        /// <summary>
        /// Production mode = false (skips unknown keys or drifted tags cleanly);
        /// Unit test mode = true (throws InvalidDataException immediately on tag mismatch).
        /// </summary>
        public static bool StrictTagMismatch
        {
            get { return StrictFlag.Value; }
            set { StrictFlag.Value = value; }
        }

        /// <summary>
        /// Production mode skips unknown keys; unit-test mode rejects them so save drift is loud.
        /// </summary>
        public static bool StrictUnknownKeys
        {
            get { return UnknownKeysStrictFlag.Value; }
            set { UnknownKeysStrictFlag.Value = value; }
        }

        public static bool AllowUnknownKeys
        {
            get { return !StrictUnknownKeys; }
            set { StrictUnknownKeys = !value; }
        }

        public static void SkipValue(IKeyedReader reader, KeyedTypeTag tag)
        {
            switch (tag)
            {
                case KeyedTypeTag.Bool:
                    reader.Read(out bool _);
                    break;
                case KeyedTypeTag.Byte:
                    reader.Read(out byte _);
                    break;
                case KeyedTypeTag.Int32:
                    reader.Read(out int _);
                    break;
                case KeyedTypeTag.UInt32:
                    reader.Read(out uint _);
                    break;
                case KeyedTypeTag.Int64:
                    reader.Read(out long _);
                    break;
                case KeyedTypeTag.Float32:
                    reader.Read(out float _);
                    break;
                case KeyedTypeTag.String:
                    reader.Read(out string _);
                    break;
                case KeyedTypeTag.Block:
                    SkipBlock(reader);
                    break;
                default:
                    throw new InvalidDataException("Unknown KeyedTypeTag: " + (byte)tag);
            }
        }

        public static void SkipBlock(IKeyedReader reader)
        {
            reader.Read(out int fieldCount);
            if (fieldCount < 0 || fieldCount > CivisConstants.MaxFieldsPerBlock)
            {
                throw new InvalidDataException("Invalid keyed block fieldCount: " + fieldCount);
            }

            for (int i = 0; i < fieldCount; i++)
            {
                reader.Read(out string _);
                reader.Read(out byte rawTag);
                SkipValue(reader, (KeyedTypeTag)rawTag);
            }
        }
    }

    public sealed class KeyedBlockWriter
    {
        private readonly List<Action<IKeyedWriter>> _entries = new List<Action<IKeyedWriter>>();

        public void WriteBool(string key, bool value)
        {
            _entries.Add(w => { w.Write(key); w.Write((byte)KeyedTypeTag.Bool); w.Write(value); });
        }

        public void WriteByte(string key, byte value)
        {
            _entries.Add(w => { w.Write(key); w.Write((byte)KeyedTypeTag.Byte); w.Write(value); });
        }

        public void WriteInt32(string key, int value)
        {
            _entries.Add(w => { w.Write(key); w.Write((byte)KeyedTypeTag.Int32); w.Write(value); });
        }

        public void WriteUInt32(string key, uint value)
        {
            _entries.Add(w => { w.Write(key); w.Write((byte)KeyedTypeTag.UInt32); w.Write(value); });
        }

        public void WriteInt64(string key, long value)
        {
            _entries.Add(w => { w.Write(key); w.Write((byte)KeyedTypeTag.Int64); w.Write(value); });
        }

        public void WriteFloat32(string key, float value)
        {
            _entries.Add(w => { w.Write(key); w.Write((byte)KeyedTypeTag.Float32); w.Write(value); });
        }

        public void WriteString(string key, string value)
        {
            string safe = value ?? string.Empty;
            _entries.Add(w => { w.Write(key); w.Write((byte)KeyedTypeTag.String); w.Write(safe); });
        }

        public void WriteBlock(string key, Action<KeyedBlockWriter> build)
        {
            var nested = new KeyedBlockWriter();
            build(nested);
            _entries.Add(w =>
            {
                w.Write(key);
                w.Write((byte)KeyedTypeTag.Block);
                nested.FlushTo(w);
            });
        }

        public void FlushTo(IKeyedWriter writer)
        {
            if (_entries.Count > CivisConstants.MaxFieldsPerBlock)
            {
                throw new InvalidDataException("KeyedBlock field count exceeds MaxFieldsPerBlock: " + _entries.Count);
            }

            writer.Write(_entries.Count);
            for (int i = 0; i < _entries.Count; i++)
            {
                _entries[i](writer);
            }
        }
    }

    public sealed class KeyedBlockReader
    {
        private readonly Dictionary<string, object> _values = new Dictionary<string, object>(StringComparer.Ordinal);
        private readonly Dictionary<string, KeyedTypeTag> _tags = new Dictionary<string, KeyedTypeTag>(StringComparer.Ordinal);

        private KeyedBlockReader()
        {
        }

        public static KeyedBlockReader ReadFrom(IKeyedReader reader)
        {
            var block = new KeyedBlockReader();
            reader.Read(out int fieldCount);
            if (fieldCount < 0 || fieldCount > CivisConstants.MaxFieldsPerBlock)
            {
                throw new InvalidDataException("Invalid keyed block fieldCount: " + fieldCount);
            }

            for (int i = 0; i < fieldCount; i++)
            {
                reader.Read(out string key);
                reader.Read(out byte rawTag);
                var tag = (KeyedTypeTag)rawTag;
                object val = ReadValue(reader, tag);
                block._tags[key] = tag;
                block._values[key] = val;
            }

            return block;
        }

        internal static object ReadValue(IKeyedReader reader, KeyedTypeTag tag)
        {
            switch (tag)
            {
                case KeyedTypeTag.Bool:
                    reader.Read(out bool b);
                    return b;
                case KeyedTypeTag.Byte:
                    reader.Read(out byte u8);
                    return u8;
                case KeyedTypeTag.Int32:
                    reader.Read(out int i32);
                    return i32;
                case KeyedTypeTag.UInt32:
                    reader.Read(out uint u32);
                    return u32;
                case KeyedTypeTag.Int64:
                    reader.Read(out long i64);
                    return i64;
                case KeyedTypeTag.Float32:
                    reader.Read(out float f32);
                    return f32;
                case KeyedTypeTag.String:
                    reader.Read(out string s);
                    return s;
                case KeyedTypeTag.Block:
                    return ReadFrom(reader);
                default:
                    throw new InvalidDataException("Unknown KeyedTypeTag: " + (byte)tag);
            }
        }

        public bool TryGetBool(string key, out bool value) => TryGetTyped(key, KeyedTypeTag.Bool, out value);
        public bool TryGetByte(string key, out byte value) => TryGetTyped(key, KeyedTypeTag.Byte, out value);
        public bool TryGetInt32(string key, out int value) => TryGetTyped(key, KeyedTypeTag.Int32, out value);
        public bool TryGetUInt32(string key, out uint value) => TryGetTyped(key, KeyedTypeTag.UInt32, out value);
        public bool TryGetInt64(string key, out long value) => TryGetTyped(key, KeyedTypeTag.Int64, out value);
        public bool TryGetFloat32(string key, out float value) => TryGetTyped(key, KeyedTypeTag.Float32, out value);
        public bool TryGetString(string key, out string value) => TryGetTyped(key, KeyedTypeTag.String, out value);
        public bool TryGetBlock(string key, out KeyedBlockReader value) => TryGetTyped(key, KeyedTypeTag.Block, out value);

        public bool GetBool(string key, bool fallback = false) => TryGetBool(key, out bool v) ? v : fallback;
        public byte GetByte(string key, byte fallback = 0) => TryGetByte(key, out byte v) ? v : fallback;
        public int GetInt32(string key, int fallback = 0) => TryGetInt32(key, out int v) ? v : fallback;
        public uint GetUInt32(string key, uint fallback = 0) => TryGetUInt32(key, out uint v) ? v : fallback;
        public long GetInt64(string key, long fallback = 0) => TryGetInt64(key, out long v) ? v : fallback;
        public float GetFloat32(string key, float fallback = 0f) => TryGetFloat32(key, out float v) ? v : fallback;
        public string GetString(string key, string fallback = "") => TryGetString(key, out string v) ? v : fallback;

        public bool Contains(string key)
        {
            return _values.ContainsKey(key);
        }

        public KeyedTypeTag GetTag(string key)
        {
            return _tags.TryGetValue(key, out KeyedTypeTag tag) ? tag : KeyedTypeTag.Block;
        }

        public bool TryReadValue(string key, out object value)
        {
            if (!_values.TryGetValue(key, out value))
            {
                if (!KeyedCodec.AllowUnknownKeys)
                {
                    throw new InvalidDataException("Unknown keyed field '" + key + "'.");
                }

                return false;
            }

            return true;
        }

        public void FlushTo(IKeyedWriter writer)
        {
            writer.Write(_values.Count);
            foreach (var entry in _values)
            {
                writer.Write(entry.Key);
                writer.Write((byte)_tags[entry.Key]);
                WriteValue(writer, _tags[entry.Key], entry.Value);
            }
        }

        private static void WriteValue(IKeyedWriter writer, KeyedTypeTag tag, object value)
        {
            switch (tag)
            {
                case KeyedTypeTag.Bool:
                    writer.Write((bool)value);
                    break;
                case KeyedTypeTag.Byte:
                    writer.Write((byte)value);
                    break;
                case KeyedTypeTag.Int32:
                    writer.Write((int)value);
                    break;
                case KeyedTypeTag.UInt32:
                    writer.Write((uint)value);
                    break;
                case KeyedTypeTag.Int64:
                    writer.Write((long)value);
                    break;
                case KeyedTypeTag.Float32:
                    writer.Write((float)value);
                    break;
                case KeyedTypeTag.String:
                    writer.Write((string)value);
                    break;
                case KeyedTypeTag.Block:
                    ((KeyedBlockReader)value).FlushTo(writer);
                    break;
                default:
                    throw new InvalidDataException("Unknown KeyedTypeTag: " + (byte)tag);
            }
        }

        private bool TryGetTyped<T>(string key, KeyedTypeTag expectedTag, out T value)
        {
            if (!_tags.TryGetValue(key, out KeyedTypeTag actualTag))
            {
                if (!KeyedCodec.AllowUnknownKeys)
                {
                    throw new InvalidDataException("Unknown keyed field '" + key + "'.");
                }

                value = default(T);
                return false;
            }

            if (actualTag != expectedTag)
            {
                if (KeyedCodec.StrictTagMismatch)
                {
                    throw new InvalidDataException(
                        "Key '" + key + "' tag mismatch: expected " + expectedTag + ", got " + actualTag + ".");
                }

                value = default(T);
                return false;
            }

            value = (T)_values[key];
            return true;
        }
    }

    public sealed class MemoryKeyedStream : IKeyedWriter, IKeyedReader, IDisposable
    {
        private readonly MemoryStream _stream;
        private readonly BinaryWriter _writer;
        private BinaryReader _reader;

        public MemoryKeyedStream()
        {
            _stream = new MemoryStream();
            _writer = new BinaryWriter(_stream, Encoding.UTF8, leaveOpen: true);
        }

        public MemoryKeyedStream(byte[] existingBytes)
        {
            if (existingBytes == null)
            {
                throw new ArgumentNullException(nameof(existingBytes));
            }

            _stream = new MemoryStream(existingBytes, writable: false);
            _writer = null;
            _reader = new BinaryReader(_stream, Encoding.UTF8, leaveOpen: true);
        }

        public void ResetForRead()
        {
            _writer?.Flush();
            _stream.Position = 0;
            _reader = new BinaryReader(_stream, Encoding.UTF8, leaveOpen: true);
        }

        public byte[] ToArray()
        {
            _writer?.Flush();
            return _stream.ToArray();
        }

        public void Write(bool value) => EnsureWriter().Write(value);
        public void Write(byte value) => EnsureWriter().Write(value);
        public void Write(int value) => EnsureWriter().Write(value);
        public void Write(uint value) => EnsureWriter().Write(value);
        public void Write(long value) => EnsureWriter().Write(value);
        public void Write(float value) => EnsureWriter().Write(value);
        public void Write(string value) => EnsureWriter().Write(value ?? string.Empty);

        public void Read(out bool value) => value = EnsureReader().ReadBoolean();
        public void Read(out byte value) => value = EnsureReader().ReadByte();
        public void Read(out int value) => value = EnsureReader().ReadInt32();
        public void Read(out uint value) => value = EnsureReader().ReadUInt32();
        public void Read(out long value) => value = EnsureReader().ReadInt64();
        public void Read(out float value) => value = EnsureReader().ReadSingle();
        public void Read(out string value) => value = EnsureReader().ReadString();

        private BinaryWriter EnsureWriter()
        {
            if (_writer == null)
            {
                throw new InvalidOperationException("MemoryKeyedStream is read-only.");
            }

            return _writer;
        }

        private BinaryReader EnsureReader()
        {
            if (_reader == null)
            {
                ResetForRead();
            }

            return _reader;
        }

        public void Dispose()
        {
            _reader?.Dispose();
            _writer?.Dispose();
            _stream.Dispose();
        }
    }
}
