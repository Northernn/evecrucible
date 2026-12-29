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
    Object,
    ObjectEx
}

public sealed class PyNone : PyRep { public override PyRepKind Kind => PyRepKind.None; }
public sealed class PyBool(bool value) : PyRep { public bool Value { get; } = value; public override PyRepKind Kind => PyRepKind.Bool; }
public sealed class PyInt(long value) : PyRep { public long Value { get; } = value; public override PyRepKind Kind => PyRepKind.Int; }
public sealed class PyString(string value) : PyRep { public string Value { get; } = value; public override PyRepKind Kind => PyRepKind.String; }
public sealed class PyTuple(IReadOnlyList<PyRep> items) : PyRep { public IReadOnlyList<PyRep> Items { get; } = items; public override PyRepKind Kind => PyRepKind.Tuple; }
public sealed class PyDict(Dictionary<PyRep, PyRep> entries) : PyRep { public Dictionary<PyRep, PyRep> Entries { get; } = entries; public override PyRepKind Kind => PyRepKind.Dict; }
public sealed class PySubStruct(PyRep sub) : PyRep { public PyRep Sub { get; } = sub; public override PyRepKind Kind => PyRepKind.SubStruct; }

public sealed class PySubStream(byte[] rawData, PyRep? decoded = null) : PyRep
{
    public byte[] RawData { get; } = rawData;
    public PyRep? Decoded { get; set; } = decoded;
    public override PyRepKind Kind => PyRepKind.SubStream;
}


public sealed class PyLong(System.Numerics.BigInteger value) : PyRep
{
    public System.Numerics.BigInteger Value { get; } = value;
    public override PyRepKind Kind => PyRepKind.Long;
}

public sealed class PyFloat(double value) : PyRep
{
    public double Value { get; } = value;
    public override PyRepKind Kind => PyRepKind.Float;
}

public sealed class PyWString(string value) : PyRep
{
    public string Value { get; } = value;
    public override PyRepKind Kind => PyRepKind.WString;
}

public sealed class PyBuffer(byte[] data) : PyRep
{
    public byte[] Data { get; } = data;
    public override PyRepKind Kind => PyRepKind.Buffer;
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

