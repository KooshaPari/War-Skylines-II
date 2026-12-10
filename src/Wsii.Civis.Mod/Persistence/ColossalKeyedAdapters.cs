using Colossal.Serialization.Entities;
using Wsii.Civis.Core;

namespace Wsii.Civis.Mod.Persistence
{
    public sealed class ColossalKeyedWriter : IKeyedWriter
    {
        private readonly IWriter _writer;

        public ColossalKeyedWriter(IWriter writer)
        {
            _writer = writer;
        }

        public void Write(bool value) => _writer.Write(value);
        public void Write(byte value) => _writer.Write(value);
        public void Write(int value) => _writer.Write(value);
        public void Write(uint value) => _writer.Write(value);
        public void Write(long value) => _writer.Write(value);
        public void Write(float value) => _writer.Write(value);
        public void Write(string value) => _writer.Write(value ?? string.Empty);
    }

    public sealed class ColossalKeyedReader : IKeyedReader
    {
        private readonly IReader _reader;

        public ColossalKeyedReader(IReader reader)
        {
            _reader = reader;
        }

        public void Read(out bool value) => _reader.Read(out value);
        public void Read(out byte value) => _reader.Read(out value);
        public void Read(out int value) => _reader.Read(out value);
        public void Read(out uint value) => _reader.Read(out value);
        public void Read(out long value) => _reader.Read(out value);
        public void Read(out float value) => _reader.Read(out value);
        public void Read(out string value) => _reader.Read(out value);
    }
}
