using System.Numerics;

namespace EveCrucible.Python;

public abstract class PyRep
{
    public abstract PyRepKind Kind { get; }
}

public enum PyRepKind
{
    None,
    Int,
    Long,
    Float,
    Bool,
    String,
    WString,
    Buffer,
    Tuple,
    List,
    Dict,
    SubStruct,
    SubStream,
    ChecksumedStream,
    Token,
    Object,
    ObjectEx
}

public sealed class PyNone : PyRep
{
    public override PyRepKind Kind => PyRepKind.None;

    public override bool Equals(object? obj) => obj is PyNone;
    public override int GetHashCode() => 0;
}

public sealed class PyBool(bool value) : PyRep
{
    public bool Value { get; } = value;
    public override PyRepKind Kind => PyRepKind.Bool;

    public override bool Equals(object? obj) => obj is PyBool other && Value == other.Value;
    public override int GetHashCode() => Value.GetHashCode();
}

public sealed class PyInt(long value) : PyRep
{
    public long Value { get; } = value;
    public override PyRepKind Kind => PyRepKind.Int;

    public override bool Equals(object? obj) => obj is PyInt other && Value == other.Value;
    public override int GetHashCode() => Value.GetHashCode();
}

public sealed class PyString(string value) : PyRep
{
    public string Value { get; } = value;
    public override PyRepKind Kind => PyRepKind.String;

    public override bool Equals(object? obj) => obj is PyString other && Value == other.Value;
    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Value);
}

public sealed class PyTuple(IReadOnlyList<PyRep> items) : PyRep
{
    public IReadOnlyList<PyRep> Items { get; } = items;
    public override PyRepKind Kind => PyRepKind.Tuple;
}

public sealed class PyDict(Dictionary<PyRep, PyRep> entries) : PyRep
{
    public Dictionary<PyRep, PyRep> Entries { get; } = entries;
    public override PyRepKind Kind => PyRepKind.Dict;
}

public sealed class PySubStruct(PyRep sub) : PyRep
{
    public PyRep Sub { get; } = sub;
    public override PyRepKind Kind => PyRepKind.SubStruct;
}

public sealed class PySubStream(byte[] rawData, PyRep? decoded = null) : PyRep
{
    public byte[] RawData { get; } = rawData;
    public PyRep? Decoded { get; set; } = decoded;
    public override PyRepKind Kind => PyRepKind.SubStream;
}

public sealed class PyLong(BigInteger value) : PyRep
{
    public BigInteger Value { get; } = value;
    public override PyRepKind Kind => PyRepKind.Long;

    public override bool Equals(object? obj) => obj is PyLong other && Value == other.Value;
    public override int GetHashCode() => Value.GetHashCode();
}

public sealed class PyFloat(double value) : PyRep
{
    public double Value { get; } = value;
    public override PyRepKind Kind => PyRepKind.Float;

    public override bool Equals(object? obj) => obj is PyFloat other && Value.Equals(other.Value);
    public override int GetHashCode() => Value.GetHashCode();
}

public sealed class PyWString(string value) : PyRep
{
    public string Value { get; } = value;
    public override PyRepKind Kind => PyRepKind.WString;

    public override bool Equals(object? obj) => obj is PyWString other && Value == other.Value;
    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Value);
}

public sealed class PyBuffer(byte[] data) : PyRep
{
    public byte[] Data { get; } = data;
    public override PyRepKind Kind => PyRepKind.Buffer;

    public override bool Equals(object? obj) =>
        obj is PyBuffer other && Data.AsSpan().SequenceEqual(other.Data);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.AddBytes(Data);
        return hash.ToHashCode();
    }
}

public sealed class PyList(IReadOnlyList<PyRep> items) : PyRep
{
    public IReadOnlyList<PyRep> Items { get; } = items;
    public override PyRepKind Kind => PyRepKind.List;
}

public sealed class PyChecksumedStream(byte[] rawData, uint checksum, PyRep? decoded = null) : PyRep
{
    public byte[] RawData { get; } = rawData;
    public uint Checksum { get; } = checksum;
    public PyRep? Decoded { get; set; } = decoded;
    public override PyRepKind Kind => PyRepKind.ChecksumedStream;
}

public sealed class PyObject(bool isType2, string typeName, PyRep args) : PyRep
{
    public bool IsType2 { get; } = isType2;
    public string TypeName { get; } = typeName;
    public PyRep Args { get; } = args;
    public override PyRepKind Kind => PyRepKind.Object;
}

public sealed class PyObjectEx(bool isType2, PyRep header, IReadOnlyList<PyRep> listData, IDictionary<PyRep, PyRep> dictData) : PyRep
{
    public bool IsType2 { get; } = isType2;
    public PyRep Header { get; } = header;
    public IReadOnlyList<PyRep> ListData { get; } = listData;
    public IDictionary<PyRep, PyRep> DictData { get; } = dictData;
    public override PyRepKind Kind => PyRepKind.ObjectEx;
}

public sealed class PyToken(string token) : PyRep
{
    public string Token { get; } = token;
    public override PyRepKind Kind => PyRepKind.Token;
}
