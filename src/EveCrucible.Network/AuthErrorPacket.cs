using System.Numerics;
using EveCrucible.Python;

namespace EveCrucible.Network;

public static class AuthErrorPacket
{
    public static byte[] BuildGpsTransportClosed(
        string reason,
        string? reasonCode = null,
        string origin = "server",
        string region = "ccp",
        double version = 7.31,
        int build = 360229,
        string codename = "EVE-EVE-TRANQUILITY",
        int machoVersion = 320)
    {


	var argsTuple = new PyTuple(new PyRep[]
	{
	    new PyString(reason)
	});

	var kwDict = new Dictionary<PyRep, PyRep>
	{
	    [new PyString("reasonArgs")] = new PyDict(new Dictionary<PyRep, PyRep>()),
	    [new PyString("clock")] = new PyLong(new BigInteger(DateTime.UtcNow.ToFileTimeUtc())),
	    [new PyString("region")] = new PyString(region),
	    [new PyString("reason")] = new PyString(reason),
	    [new PyString("version")] = new PyFloat(version),
	    [new PyString("build")] = new PyInt(build),
	    [new PyString("codename")] = new PyString(codename),
	    [new PyString("machoVersion")] = new PyInt(machoVersion),
	};

        if (!string.IsNullOrEmpty(reasonCode))
            kwDict[new PyString("reasonCode")] = new PyString(reasonCode);

        var header = new PyTuple(new PyRep[]
        {
            new PyToken("exceptions.GPSTransportClosed"),
            argsTuple,
            new PyDict(kwDict),
        });

        var objEx = new PyObjectEx(
            isType2: false,
            header: header,
            listData: Array.Empty<PyRep>(),
            dictData: new Dictionary<PyRep, PyRep>());

        var writer = new MarshalWriter();
        writer.WriteValue(objEx);
        return writer.ToArray();
    }


    public static byte[] BuildMachoErrorPacket(
        string reason,
        string? reasonCode = null,
        int sourceNodeId = 1,
        int destClientId = 0)
    {
        byte[] exBytes = BuildGpsTransportClosed(reason, reasonCode);
        var exSubStream = new PySubStream(exBytes);

        var bodyTuple = new PyTuple(
        [
            new PyInt(12),
            new PyTuple([new PyInt(sourceNodeId), new PyNone(), new PyNone()]),
            new PyTuple([new PyInt(destClientId), new PyNone(), new PyNone()]),
            new PyTuple([exSubStream]),
        ]);

        var packet = new PyObject(false, "macho.Notification", bodyTuple);
        var writer = new MarshalWriter();
        writer.WriteValue(packet);
        return writer.ToArray();
    }
}
