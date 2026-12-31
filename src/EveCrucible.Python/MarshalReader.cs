using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;

namespace EveCrucible.Python;

public sealed class MarshalReader(ReadOnlySpan<byte> data, IReadOnlyList<string>? stringTable = null)
{
    private readonly List<PyRep?> _storedObjects = [];
    private readonly Queue<uint> _storageIndices = new();
    private readonly byte[] _data = data.ToArray();
    private readonly IReadOnlyList<string> _stringTable = stringTable ?? Array.Empty<string>();

    private int _offset;
    private int _bodyEnd;

    public PyRep ReadRoot()
    {
        _offset = 0;
        _bodyEnd = _data.Length;

        byte header = ReadByte();
        if (header != (byte)MarshalOpcode.Header)
            throw new InvalidDataException($"Unexpected marshal header: 0x{header:X2}");

        int saveCount = ReadInt32LE();
        if (saveCount < 0 || saveCount > 1_000_000)
            throw new InvalidDataException($"Invalid marshal save count: {saveCount}");

        long tableBytes = (long)saveCount * sizeof(uint);
        if (tableBytes > _data.Length - _offset)
            throw new EndOfStreamException("Save index table exceeds stream length.");

        _bodyEnd = _data.Length - (int)tableBytes;

        _storedObjects.Clear();
        _storedObjects.AddRange(Enumerable.Repeat<PyRep?>(null, saveCount));

        _storageIndices.Clear();
        int tableOffset = _bodyEnd;
        for (int i = 0; i < saveCount; i++)
        {
            uint idx = BinaryPrimitives.ReadUInt32LittleEndian(_data.AsSpan(tableOffset, 4));
            _storageIndices.Enqueue(idx);
            tableOffset += 4;
        }

        return ReadValue();
    }

    public PyRep ReadValue()
    {
        byte rawOpcode = ReadByte();
        bool save = (rawOpcode & (byte)MarshalOpcode.SaveMask) != 0;
        var opcode = (MarshalOpcode)(rawOpcode & (byte)MarshalOpcode.OpcodeMask);

        uint storageIndex = save ? DequeueStorageIndex() : 0;

        PyRep value = opcode switch
        {
            MarshalOpcode.None => new PyNone(),
            MarshalOpcode.True => new PyBool(true),
            MarshalOpcode.False => new PyBool(false),
            MarshalOpcode.ZeroInteger => new PyInt(0),
            MarshalOpcode.OneInteger => new PyInt(1),
            MarshalOpcode.Byte => new PyInt((sbyte)ReadByte()),
            MarshalOpcode.SignedShort => new PyInt(BinaryPrimitives.ReadInt16LittleEndian(ReadSpan(2))),
	    MarshalOpcode.VarInteger => ReadVarInteger(),
            MarshalOpcode.Long => new PyInt(BinaryPrimitives.ReadInt32LittleEndian(ReadSpan(4))),
            MarshalOpcode.LongLong => new PyInt(BinaryPrimitives.ReadInt64LittleEndian(ReadSpan(8))),
            MarshalOpcode.ZeroReal => new PyFloat(0.0),
            MarshalOpcode.Real => new PyFloat(BinaryPrimitives.ReadDoubleLittleEndian(ReadSpan(8))),
            MarshalOpcode.EmptyString => new PyString(string.Empty),
            MarshalOpcode.CharString => new PyString(Encoding.Latin1.GetString(ReadSpan(1))),
            MarshalOpcode.ShortString => new PyString(Encoding.Latin1.GetString(ReadSpan(ReadByte()))),
            MarshalOpcode.LongString => new PyString(Encoding.Latin1.GetString(ReadSpan(ReadSize()))),
            MarshalOpcode.EmptyWString => new PyWString(string.Empty),
            MarshalOpcode.WStringUCS2Char => new PyWString(Encoding.Unicode.GetString(ReadSpan(2))),
            MarshalOpcode.WStringUCS2 => new PyWString(Encoding.Unicode.GetString(ReadSpan(ReadSize() * 2))),
            MarshalOpcode.WStringUTF8 => new PyWString(Encoding.UTF8.GetString(ReadSpan(ReadSize()))),
            MarshalOpcode.StringTableItem => ReadStringTableEntry(),
            MarshalOpcode.Buffer => new PyBuffer(ReadSpan(ReadSize()).ToArray()),
            MarshalOpcode.EmptyTuple => new PyTuple([]),
            MarshalOpcode.OneTuple => new PyTuple([ReadValue()]),
            MarshalOpcode.Tuple => ReadTuple(),
            MarshalOpcode.EmptyList => new PyList([]),
            MarshalOpcode.OneList => new PyList([ReadValue()]),
            MarshalOpcode.List => ReadList(),
            MarshalOpcode.Dict => ReadDict(),
            MarshalOpcode.SubStruct => new PySubStruct(ReadValue()),
            MarshalOpcode.SubStream => ReadSubStream(),
            MarshalOpcode.TwoTuple => new PyTuple([ReadValue(), ReadValue()]),
            MarshalOpcode.SavedStreamElement => ReadSavedStreamElement(),
            MarshalOpcode.ObjectEx1 => ReadObjectEx(isType2: false),
            MarshalOpcode.ObjectEx2 => ReadObjectEx(isType2: true),
            MarshalOpcode.Object => ReadObject(),
	    MarshalOpcode.Token => new PyString(Encoding.Latin1.GetString(ReadSpan(ReadByte()))),
            _ => throw new NotSupportedException($"Marshal opcode 0x{rawOpcode:X2} at offset {_offset - 1}")
        };

        if (storageIndex != 0)
            StoreObject(storageIndex, value);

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

    private byte ReadByte() =>
        _offset < _bodyEnd ? _data[_offset++] : throw new EndOfStreamException();

    private int ReadInt32LE() => BinaryPrimitives.ReadInt32LittleEndian(ReadSpan(4));

    private ReadOnlySpan<byte> ReadSpan(int length)
    {
        if (length < 0 || _offset + length > _bodyEnd)
            throw new EndOfStreamException();
        var span = _data.AsSpan(_offset, length);
        _offset += length;
        return span;
    }

    private uint DequeueStorageIndex() =>
        _storageIndices.Count > 0
            ? _storageIndices.Dequeue()
            : throw new InvalidDataException("Marshal save-index table exhausted.");

    private void StoreObject(uint index, PyRep value)
    {
        if (index == 0)
            return;

        int zeroBased = (int)index - 1;
        if (zeroBased < 0 || zeroBased >= _storedObjects.Count)
            throw new InvalidDataException($"Stored object index {index} out of range ({_storedObjects.Count}).");

        _storedObjects[zeroBased] = value;
    }

    private PyRep ReadSavedStreamElement()
    {
        int index = ReadSize();
        int zeroBased = index - 1;
        if (zeroBased < 0 || zeroBased >= _storedObjects.Count || _storedObjects[zeroBased] is null)
            throw new InvalidDataException($"Invalid saved stream element index: {index}");

        return _storedObjects[zeroBased]!;
    }

    private PyObjectEx ReadObjectEx(bool isType2)
    {
        PyRep header = ReadValue();
        var listData = new List<PyRep>();
        var dictData = new Dictionary<PyRep, PyRep>();

        while (PeekByte() != (byte)MarshalOpcode.PackedTerminator)
            listData.Add(ReadValue());

        // Consume first PackedTerminator
        _ = ReadByte();

        while (PeekByte() != (byte)MarshalOpcode.PackedTerminator)
        {
            PyRep key = ReadValue();
            PyRep value = ReadValue();
            dictData[key] = value;
        }

        // Consume second PackedTerminator
        _ = ReadByte();

        return new PyObjectEx(isType2, header, listData, dictData);
    }

    private PyObject ReadObject()
    {
        PyRep type = ReadValue();
        if (type is not PyString typeStr)
            throw new InvalidDataException($"PyObject expected string type, got {type.Kind}.");

        PyRep arguments = ReadValue();
        return new PyObject(false, typeStr.Value, arguments);
    }

    private PyRep ReadVarInteger()
    {
        int length = ReadSize();
        ReadOnlySpan<byte> bytes = ReadSpan(length);

        if (length == 0)
            return new PyInt(0);

        if (length <= sizeof(int))
        {
            int value = 0;
            bytes.CopyTo(MemoryMarshal.AsBytes(new Span<int>(ref value)));
            return new PyInt(value);
        }

        if (length <= sizeof(long))
        {
            long value = 0;
            bytes.CopyTo(MemoryMarshal.AsBytes(new Span<long>(ref value)));
            return new PyInt(value);
        }

        return new PyBuffer(bytes.ToArray());
    }

    private byte PeekByte() =>
        _offset < _bodyEnd ? _data[_offset] : throw new EndOfStreamException();
}
