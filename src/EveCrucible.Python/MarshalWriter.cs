using System.Buffers.Binary;
using System.Text;

namespace EveCrucible.Python;

public sealed class MarshalWriter
{
    private readonly MemoryStream _stream = new();

    public byte[] ToArray(bool includeHeader = true)
    {
        if (!includeHeader)
            return _stream.ToArray();

        var result = new byte[_stream.Length + 1];
        result[0] = 0x7E;
        _stream.ToArray().CopyTo(result, 1);
        return result;
    }

    public void WriteValue(PyRep value)
    {
        switch (value)
        {
            case PyNone:
                _stream.WriteByte(0x01); // Confirm exact opcode byte in evemu_Crucible
                break;

            case PyBool b:
                _stream.WriteByte(b.Value ? (byte)0x26 : (byte)0x27); // Placeholder: verify against Crucible
                break;

            case PyInt i:
                WriteInt(i.Value);
                break;

            case PyString s:
                WriteAsciiString(s.Value);
                break;

            case PyTuple t:
                WriteTuple(t);
                break;

            default:
                throw new NotSupportedException($"MarshalWriter does not yet support {value.Kind}");
        }
    }

    private void WriteInt(long value)
    {
        if (value is >= int.MinValue and <= int.MaxValue)
        {
            _stream.WriteByte(0x05); // Placeholder: verify Int32 opcode in evemu_Crucible
            Span<byte> buf = stackalloc byte[4];
            BinaryPrimitives.WriteInt32LittleEndian(buf, (int)value);
            _stream.Write(buf);
            return;
        }

        _stream.WriteByte(0x06); // Placeholder: verify Int64 opcode
        Span<byte> buf64 = stackalloc byte[8];
        BinaryPrimitives.WriteInt64LittleEndian(buf64, value);
        _stream.Write(buf64);
    }

    private void WriteAsciiString(string value)
    {
        byte[] bytes = Encoding.ASCII.GetBytes(value);
        _stream.WriteByte(0x13); // Placeholder: verify string opcode
        WriteSize(bytes.Length);
        _stream.Write(bytes);
    }

    private void WriteTuple(PyTuple tuple)
    {
        _stream.WriteByte(0x1E); // Placeholder: verify tuple opcode
        WriteSize(tuple.Items.Count);
        foreach (var item in tuple.Items)
            WriteValue(item);
    }

    private void WriteSize(int length)
    {
        // EVE marshal uses variable-length size encoding for larger counts;
        // start with a helper and match evemu_Crucible's exact ReadSize/WriteSize logic.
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
}
