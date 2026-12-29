using System.Buffers.Binary;
using System.Numerics;
using System.Text;

namespace EveCrucible.Python;

public sealed class MarshalReader(ReadOnlySpan<byte> data, IReadOnlyList<string>? stringTable = null)
{
    private readonly byte[] _data = data.ToArray();
    private readonly IReadOnlyList<string> _stringTable = stringTable ?? Array.Empty<string>();
    private readonly List<PyRep> _savedObjects = [];
    private int _offset;

    public PyRep ReadRoot()
    {
        byte header = ReadByte();
        if (header != (byte)MarshalOpcode.Header)
            throw new InvalidDataException($"Unexpected marshal header: 0x{header:X2}");

        int saveCount = ReadInt32LE();
        if (saveCount < 0 || saveCount > 1_000_000)
            throw new InvalidDataException($"Invalid marshal save count: {saveCount}");

        _savedObjects.Clear();
        _savedObjects.EnsureCapacity(saveCount);

        return ReadValue();
    }

    public PyRep ReadValue()
    {
        byte rawOpcode = ReadByte();
        bool save = (rawOpcode & (byte)MarshalOpcode.SaveMask) != 0;
        var opcode = (MarshalOpcode)(rawOpcode & ~((byte)MarshalOpcode.SaveMask | (byte)MarshalOpcode.UnknownMask));

        PyRep value = opcode switch
        {
            MarshalOpcode.None => new PyNone(),
            MarshalOpcode.BoolTrue => new PyBool(true),
            MarshalOpcode.BoolFalse => new PyBool(false),
            MarshalOpcode.Int0 => new PyInt(0),
            MarshalOpcode.Int1 => new PyInt(1),
            MarshalOpcode.Int8 => new PyInt((sbyte)ReadByte()),
            MarshalOpcode.Int16 => new PyInt(BinaryPrimitives.ReadInt16LittleEndian(ReadSpan(2))),
            MarshalOpcode.Int32 => new PyInt(BinaryPrimitives.ReadInt32LittleEndian(ReadSpan(4))),
            MarshalOpcode.Int64 => new PyInt(BinaryPrimitives.ReadInt64LittleEndian(ReadSpan(8))),
            MarshalOpcode.RealZero => new PyFloat(0.0),
            MarshalOpcode.Real => new PyFloat(BinaryPrimitives.ReadDoubleLittleEndian(ReadSpan(8))),
            MarshalOpcode.StringEmpty => new PyString(string.Empty),
            MarshalOpcode.StringChar => new PyString(Encoding.Latin1.GetString(ReadSpan(1))),
            MarshalOpcode.String => new PyString(Encoding.Latin1.GetString(ReadSpan(ReadSize()))),
            MarshalOpcode.WStringEmpty => new PyWString(string.Empty),
            MarshalOpcode.WStringChar => new PyWString(Encoding.Unicode.GetString(ReadSpan(2))),
            MarshalOpcode.WString => new PyWString(Encoding.Unicode.GetString(ReadSpan(ReadSize() * 2))),
            MarshalOpcode.StringTable => ReadStringTableEntry(),
            MarshalOpcode.Buffer => new PyBuffer(ReadSpan(ReadSize()).ToArray()),
            MarshalOpcode.TupleEmpty => new PyTuple([]),
            MarshalOpcode.TupleOne => new PyTuple([ReadValue()]),
            MarshalOpcode.Tuple => ReadTuple(),
            MarshalOpcode.ListEmpty => new PyList([]),
            MarshalOpcode.ListOne => new PyList([ReadValue()]),
            MarshalOpcode.List => ReadList(),
            MarshalOpcode.Dict => ReadDict(),
            MarshalOpcode.SubStruct => new PySubStruct(ReadValue()),
            MarshalOpcode.SubStream => ReadSubStream(),
            _ => throw new NotSupportedException($"Marshal opcode 0x{rawOpcode:X2} at offset {_offset - 1}")
        };

        if (save)
            _savedObjects.Add(value);

        return value;
    }

    private PyString ReadStringTableEntry()
    {
        byte index = ReadByte();
        if (index >= _stringTable.Count)
            throw new InvalidDataException($"StringTable index {index} out of range ({_stringTable.Count})");
        return new PyString(_stringTable[index]);
    }

    private PyTuple ReadTuple()
    {
        int count = ReadSize();
        var items = new PyRep[count];
        for (int i = 0; i < count; i++)
            items[i] = ReadValue();
        return new PyTuple(items);
    }

    private PyList ReadList()
    {
        int count = ReadSize();
        var items = new PyRep[count];
        for (int i = 0; i < count; i++)
            items[i] = ReadValue();
        return new PyList(items);
    }

    private PyDict ReadDict()
    {
        int count = ReadSize();
        var dict = new Dictionary<PyRep, PyRep>(count);
        for (int i = 0; i < count; i++)
        {
            PyRep val = ReadValue();
            PyRep key = ReadValue();
            dict[key] = val;
        }
        return new PyDict(dict);
    }

    private PySubStream ReadSubStream()
    {
        int length = ReadSize();
        byte[] raw = ReadSpan(length).ToArray();
        PyRep? decoded = null;
        if (raw.Length > 0 && raw[0] == (byte)MarshalOpcode.Header)
            decoded = new MarshalReader(raw, _stringTable).ReadRoot();
        return new PySubStream(raw, decoded);
    }

    private int ReadSize()
    {
        byte b = ReadByte();
        if (b < 0xFF)
            return b;
        return ReadInt32LE();
    }

    private byte ReadByte() => _offset < _data.Length ? _data[_offset++] : throw new EndOfStreamException();

    private int ReadInt32LE() => BinaryPrimitives.ReadInt32LittleEndian(ReadSpan(4));

    private ReadOnlySpan<byte> ReadSpan(int length)
    {
        if (length < 0 || _offset + length > _data.Length)
            throw new EndOfStreamException();
        var span = _data.AsSpan(_offset, length);
        _offset += length;
        return span;
    }
}
