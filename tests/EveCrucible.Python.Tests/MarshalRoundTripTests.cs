using EveCrucible.Python;
using Xunit;

namespace EveCrucible.Python.Tests;

public class MarshalRoundTripTests
{
    [Fact]
    public void Formatter_FormatsNestedTuple()
    {
        var tuple = new PyTuple([
            new PyString("macho.CallReq"),
            new PyInt(42),
            new PyNone()
        ]);

        string formatted = PyRepFormatter.Format(tuple);

        Assert.Contains("macho.CallReq", formatted);
        Assert.Contains("Int(42)", formatted);
        Assert.Contains("None", formatted);
    }
}
