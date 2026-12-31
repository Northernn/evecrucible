using System.Buffers.Binary;
using System.Text;

namespace EveCrucible.Python;

public sealed class MarshalWriter
{
    private readonly MemoryStream _stream = new();

    public byte[] ToArray(int saveCount = 0, bool includeHeader = true)
    {
        if (saveCount < 0)
            throw new ArgumentOutOfRangeException(nameof(saveCount), "Save count cannot be negative.");

        byte[] body = _stream.ToArray();
        if (!includeHeader)
            return body;

        var result = new byte[1 + 4 + body.Length];
        result[0] = (byte)MarshalOpcode.Header;
        BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(1, 4), saveCount);
        body.CopyTo(result, 5);
        return result;
    }

    public void WriteValue(PyRep value)
    {
        switch (value)
        {
            case PyNone:
                _stream.WriteByte((byte)MarshalOpcode.None);
                break;

            case PyBool b:
                _stream.WriteByte((byte)(b.Value ? MarshalOpcode.True : MarshalOpcode.False));
                break;

            case PyInt i:
                WriteInt(i.Value);
                break;

	    case PyLong l:
                WriteInt((long)l.Value);
                break;

            case PyFloat f:
                WriteFloat(f.Value);
                break;

            case PyString s:
                WriteAsciiString(s.Value);
                break;

	    case PyWString ws:
                WriteWString(ws.Value);
                break;

            case PyList l:
                WriteList(l);
                break;

            case PyTuple t:
                WriteTuple(t);
                break;

            case PyDict d:
                WriteDict(d);
                break;

	    case PySubStruct sub:
	        _stream.WriteByte((byte)MarshalOpcode.SubStruct);
	        WriteValue(sub.Sub);
	        break;

	    case PyObject obj:
	        WriteObject(obj);
	        break;

	    case PySubStream sub:
	        WriteSubStream(sub);
	        break;

	    case PyBuffer buf:
                _stream.WriteByte((byte)MarshalOpcode.Buffer);
                WriteSize(buf.Data.Length);
                _stream.Write(buf.Data);
                break;

	    case PyObjectEx objEx:
	        WriteObjectEx(objEx);
	        break;

	    case PyToken tok:
	        WriteToken(tok);
	        break;

            default:
                throw new NotSupportedException($"MarshalWriter does not yet support {value.Kind}");
        }
    }

    private void WriteInt(long value)
    {
        if (value == 0) { _stream.WriteByte((byte)MarshalOpcode.ZeroInteger); return; }
        if (value == 1) { _stream.WriteByte((byte)MarshalOpcode.OneInteger); return; }

        if (value is >= sbyte.MinValue and <= sbyte.MaxValue)
        {
            _stream.WriteByte((byte)MarshalOpcode.Byte);
            _stream.WriteByte(unchecked((byte)(sbyte)value));
            return;
        }

        if (value is >= short.MinValue and <= short.MaxValue)
        {
            _stream.WriteByte((byte)MarshalOpcode.SignedShort);
            Span<byte> buf = stackalloc byte[2];
            BinaryPrimitives.WriteInt16LittleEndian(buf, (short)value);
            _stream.Write(buf);
            return;
        }

        if (value is >= int.MinValue and <= int.MaxValue)
        {
            _stream.WriteByte((byte)MarshalOpcode.Long);
            Span<byte> buf = stackalloc byte[4];
            BinaryPrimitives.WriteInt32LittleEndian(buf, (int)value);
            _stream.Write(buf);
            return;
        }

        _stream.WriteByte((byte)MarshalOpcode.LongLong);
        Span<byte> buf64 = stackalloc byte[8];
        BinaryPrimitives.WriteInt64LittleEndian(buf64, value);
        _stream.Write(buf64);
    }

    private void WriteFloat(double value)
    {
        if (value == 0.0)
        {
            _stream.WriteByte((byte)MarshalOpcode.ZeroReal);
            return;
        }

        _stream.WriteByte((byte)MarshalOpcode.Real);
        Span<byte> buf = stackalloc byte[8];
        BinaryPrimitives.WriteInt64LittleEndian(buf, BitConverter.DoubleToInt64Bits(value));
        _stream.Write(buf);
    }

    private void WriteAsciiString(string value)
    {
        if (value.Length == 0)
        {
            _stream.WriteByte((byte)MarshalOpcode.EmptyString);
            return;
        }

        byte[] bytes = Encoding.Latin1.GetBytes(value);
        if (bytes.Length == 1)
        {
            _stream.WriteByte((byte)MarshalOpcode.CharString);
            _stream.WriteByte(bytes[0]);
            return;
        }

        if (bytes.Length <= byte.MaxValue)
        {
            _stream.WriteByte((byte)MarshalOpcode.ShortString);
            _stream.WriteByte((byte)bytes.Length);
            _stream.Write(bytes);
            return;
        }

        _stream.WriteByte((byte)MarshalOpcode.LongString);
        Span<byte> lenBuf = stackalloc byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(lenBuf, bytes.Length);
        _stream.Write(lenBuf);
        _stream.Write(bytes);
    }

    private void WriteList(PyList list)
    {
        if (list.Items.Count == 0)
        {
            _stream.WriteByte((byte)MarshalOpcode.EmptyList);
            return;
        }

        if (list.Items.Count == 1)
        {
            _stream.WriteByte((byte)MarshalOpcode.OneList);
            WriteValue(list.Items[0]);
            return;
        }

        _stream.WriteByte((byte)MarshalOpcode.List);
        WriteSize(list.Items.Count);
        foreach (var item in list.Items)
            WriteValue(item);
    }

    private void WriteTuple(PyTuple tuple)
    {
        if (tuple.Items.Count == 0)
        {
            _stream.WriteByte((byte)MarshalOpcode.EmptyTuple);
            return;
        }

        if (tuple.Items.Count == 1)
        {
            _stream.WriteByte((byte)MarshalOpcode.OneTuple);
            WriteValue(tuple.Items[0]);
            return;
        }

        if (tuple.Items.Count == 2)
        {
            _stream.WriteByte((byte)MarshalOpcode.TwoTuple);
            WriteValue(tuple.Items[0]);
            WriteValue(tuple.Items[1]);
            return;
        }

        _stream.WriteByte((byte)MarshalOpcode.Tuple);
        WriteSize(tuple.Items.Count);
        foreach (var item in tuple.Items)
            WriteValue(item);
    }

private void WriteDict(PyDict dict)
{
    _stream.WriteByte((byte)MarshalOpcode.Dict);
    WriteSize(dict.Entries.Count);
    foreach (var (key, value) in dict.Entries)
    {
        WriteValue(value);
        WriteValue(key);
    }
}

    private void WriteSize(int length)
    {
        if (length < 0xFF)
        {
            _stream.WriteByte((byte)length);
            return;
        }

        _stream.WriteByte(0xFF);
        Span<byte> buf = stackalloc byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(buf, length);
        _stream.Write(buf);
    }

    private void WriteObject(PyObject obj)
    {
        _stream.WriteByte((byte)MarshalOpcode.Object);
        WriteValue(new PyString(obj.TypeName));
        WriteValue(obj.Args);
    }

    private void WriteSubStream(PySubStream sub)
    {
        byte[] payload = sub.RawData;
        if (payload.Length == 0 && sub.Decoded is not null)
        {
	    var inner = new MarshalWriter();
	    inner.WriteValue(sub.Decoded);
	    payload = inner.ToArray(includeHeader: false);
        }

        _stream.WriteByte((byte)MarshalOpcode.SubStream);
        WriteSize(payload.Length);
        _stream.Write(payload, 0, payload.Length);
    }

    private void WriteObjectEx(PyObjectEx objEx)
    {
        _stream.WriteByte((byte)(objEx.IsType2 ? MarshalOpcode.ObjectEx2 : MarshalOpcode.ObjectEx1));
        WriteValue(objEx.Header);

        foreach (PyRep item in objEx.ListData)
            WriteValue(item);

        _stream.WriteByte((byte)MarshalOpcode.PackedTerminator);

        foreach (var kvp in objEx.DictData)
        {
            WriteValue(kvp.Key);
            WriteValue(kvp.Value);
        }

        _stream.WriteByte((byte)MarshalOpcode.PackedTerminator);
    }

    private void WriteToken(PyToken tok)
    {
        _stream.WriteByte((byte)MarshalOpcode.Token);
        byte[] bytes = Encoding.ASCII.GetBytes(tok.Token);
        _stream.WriteByte(checked((byte)bytes.Length));
        _stream.Write(bytes);
    }

    private void WriteWString(string value)
    {
        if (value.Length == 0)
        {
            _stream.WriteByte((byte)MarshalOpcode.EmptyWString);
            return;
        }

        byte[] utf8 = Encoding.UTF8.GetBytes(value);
        _stream.WriteByte((byte)MarshalOpcode.WStringUTF8);
        WriteSize(utf8.Length);
        _stream.Write(utf8);
    }

}
