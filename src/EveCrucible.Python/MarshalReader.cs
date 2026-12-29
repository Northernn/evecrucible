using System.Buffers.Binary;
using System.Text;

namespace EveCrucible.Python;

public sealed class MarshalReader(ReadOnlySpan<byte> data, IReadOnlyList<string>? stringTable = null)
{
    private readonly byte[] _data = data.ToArray();
    private readonly IReadOnlyList<string> _stringTable = stringTable ?? Array.Empty<string>();
    private int _offset;

    public PyRep ReadRoot()
    {
        byte header = ReadByte();
        if (header != 0x7E)
            throw new InvalidDataException($"Unexpected marshal header: 0x{header:X2}");

        // TODO: read saveMask / reference table size if present in your Crucible marshal spec
        return ReadValue();
    }

    public PyRep ReadValue()
    {
        byte opcode = ReadByte();
        return opcode switch
        {
            0x01 => new PyNone(),
            // Map the remaining Crucible opcodes from evemu_Crucible:
            // Tuples, Lists, Dicts, Ints, Strings, StringTable refs, SubStruct, SubStream
            _ => throw new NotSupportedException($"Marshal opcode 0x{opcode:X2} at offset {_offset - 1}")
        };
    }

    private byte ReadByte() => _offset < _data.Length ? _data[_offset++] : throw new EndOfStreamException();

    private int ReadInt32LE()
    {
        if (_offset + 4 > _data.Length) throw new EndOfStreamException();
        int v = BinaryPrimitives.ReadInt32LittleEndian(_data.AsSpan(_offset, 4));
        _offset += 4;
        return v;
    }

    private string ReadAscii(int length)
    {
        if (_offset + length > _data.Length) throw new EndOfStreamException();
        string s = Encoding.ASCII.GetString(_data, _offset, length);
        _offset += length;
        return s;
    }
}
