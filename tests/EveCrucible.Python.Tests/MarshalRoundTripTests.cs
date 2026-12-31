using EveCrucible.Python;
using Xunit;

namespace EveCrucible.Python.Tests;

public class MarshalRoundTripTests
{

[Fact]
public void ReadRoot_CapturedCryptoShake_MatchesExpectedShape()
{
    const string hex =
        "7E0000000014040E2C2B0974040000004E6F6E65201600160A1005353530383710166368616C6C656E67655F726573706F6E736568617368054001100D6D6163686F5F76657273696F6E0A3D0AD7A3703D1D40100C626F6F745F76657273696F6E04257F0500100A626F6F745F6275696C6410134556452D4556452D5452414E5155494C495459100D626F6F745F636F64656E616D651003636370100B626F6F745F726567696F6E081011636C75737465725F75736572636F756E7404AAFF0000100C70726F78795F6E6F64656964091017757365725F6C6F676F6E7175657565706F736974696F6E16010E100E696D61676573657276657275726C100B636F6E6669675F76616C73";

    byte[] wire = Convert.FromHexString(hex);
    var root = Assert.IsType<PyTuple>(
        new MarshalReader(wire, MarshalStringTable.Default).ReadRoot());

    Assert.Equal(4, root.Items.Count);
    Assert.Equal(string.Empty, Assert.IsType<PyString>(root.Items[0]).Value);

    var funcTuple = Assert.IsType<PyTuple>(root.Items[1]);
    Assert.Equal(2, funcTuple.Items.Count);
    Assert.IsType<PySubStream>(funcTuple.Items[0]);
    Assert.False(Assert.IsType<PyBool>(funcTuple.Items[1]).Value);

    var context = Assert.IsType<PyDict>(root.Items[2]);
    Assert.Empty(context.Entries);

    var response = Assert.IsType<PyDict>(root.Items[3]);
    Assert.Equal(10, response.Entries.Count);

    string formatted = PyRepFormatter.Format(root);
    Assert.Contains("challenge_responsehash", formatted);
    Assert.Contains("macho_version", formatted);
    Assert.Contains("boot_version", formatted);
    Assert.Contains("boot_build", formatted);
    Assert.Contains("boot_codename", formatted);
    Assert.Contains("boot_region", formatted);
    Assert.Contains("cluster_usercount", formatted);
    Assert.Contains("proxy_nodeid", formatted);
    Assert.Contains("user_logonqueueposition", formatted);
    Assert.Contains("config_vals", formatted);
}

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
