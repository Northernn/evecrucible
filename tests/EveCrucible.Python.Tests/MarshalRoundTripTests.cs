using EveCrucible.Python;
using Xunit;

namespace EveCrucible.Python.Tests;

public class MarshalRoundTripTests
{
    [Fact]
    public void WriteAndRead_NestedTuple_RoundTrips()
    {
        var original = new PyTuple(
        [
            new PyString("macho.CallReq"),
            new PyInt(42),
            new PyBool(true),
            new PyNone()
        ]);

        var writer = new MarshalWriter();
        writer.WriteValue(original);
        byte[] wire = writer.ToArray();

        var decoded = Assert.IsType<PyTuple>(new MarshalReader(wire).ReadRoot());
        Assert.Equal(4, decoded.Items.Count);
        Assert.Equal("macho.CallReq", Assert.IsType<PyString>(decoded.Items[0]).Value);
        Assert.Equal(42, Assert.IsType<PyInt>(decoded.Items[1]).Value);
        Assert.True(Assert.IsType<PyBool>(decoded.Items[2]).Value);
        Assert.IsType<PyNone>(decoded.Items[3]);
    }

    [Fact]
    public void WriteAndRead_DictAndFloat_RoundTrips()
    {
        var dict = new PyDict(new Dictionary<PyRep, PyRep>
        {
            [new PyString("version")] = new PyFloat(7.31),
            [new PyString("build")] = new PyInt(360229)
        });

        var writer = new MarshalWriter();
        writer.WriteValue(dict);
        byte[] wire = writer.ToArray();

        var decoded = Assert.IsType<PyDict>(new MarshalReader(wire).ReadRoot());
        Assert.Equal(2, decoded.Entries.Count);
        Assert.Equal(7.31, Assert.IsType<PyFloat>(decoded.Entries[new PyString("version")]).Value);
        Assert.Equal(360229, Assert.IsType<PyInt>(decoded.Entries[new PyString("build")]).Value);
    }
}
