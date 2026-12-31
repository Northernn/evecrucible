using System.Text;
using EveCrucible.Python;

namespace EveCrucible.Network;

public static class MachoReplyBuilder
{

    public static bool TryExtractGetInitVals(
        PyRep root,
        out PyRep source,
        out PyRep dest,
        out long callId)
    {
        source = new PyNone();
        dest = new PyNone();
        callId = 0;

        if (root is not PyObject obj || obj.Args is not PyTuple args || args.Items.Count < 5)
            return false;

        if (args.Items[3] is not PyInt callIdInt)
            return false;

        if (!ContainsGetInitVals(args.Items[4]))
            return false;

        source = args.Items[1];
        dest = args.Items[2];
        callId = callIdInt.Value;
        return true;
    }


public static byte[] BuildSessionChangeNotification(
    long sessionId,
    long userId,
    long nodeId = 1,
    long role = 1023,
    long userType = 27)
{
    long clientId = userId > 0 ? 1_000_000L * userId + 888444 : 0;

    var source = new PyObject(
        false,
        "macho.MachoAddress",
        new PyTuple([
            new PyInt(1), // PyAddress::Node
            new PyInt((int)nodeId),
            new PyNone(),
            new PyNone(),
        ]));

    var dest = new PyObject(
        false,
        "macho.MachoAddress",
        new PyTuple([
            new PyInt(2), // PyAddress::Client
            new PyLong(clientId),
            new PyNone(),
            new PyNone(),
        ]));

    var changes = new PyDict(new Dictionary<PyRep, PyRep>
    {
	[new PyString("userid")] = new PyTuple([new PyNone(), new PyInt(userId)]),
	[new PyString("userType")] = new PyTuple([new PyNone(), new PyInt(27)]),
	[new PyString("role")] = new PyTuple([new PyNone(), new PyInt(role)]),
    });

    var payload = new PyTuple([new PyInt(0), changes]);

    var body = new PyTuple([
        new PyInt(16), // SESSIONCHANGENOTIFICATION
        source,
        dest,
        userId > 0 ? new PyInt(userId) : new PyNone(),
        payload,
        new PyNone(),
        new PyNone(),
    ]);

    var packet = new PyObject(false, "macho.SessionChangeNotification", body);
    var writer = new MarshalWriter();
    writer.WriteValue(packet);
    return writer.ToArray(includeHeader: true);
}

public static byte[] BuildSessionInitialStateNotification(
    long sessionId,
    long userId,
    long clientId,
    long role = 1023,
    string address = "127.0.0.1",
    string languageId = "EN",
    long nodeId = 1,
    long sessionType = 5)
{
    var source = new PyObject(
        false,
        "macho.MachoAddress",
        new PyTuple([
            new PyInt(1), // PyAddress::Node
            new PyInt((int)nodeId),
            new PyNone(),
            new PyNone(),
        ]));

    var dest = new PyObject(
        false,
        "macho.MachoAddress",
        new PyTuple([
            new PyInt(2), // PyAddress::Client
            new PyLong(clientId),
            new PyNone(),
            new PyNone(),
        ]));

    var initialState = new PyDict(new Dictionary<PyRep, PyRep>
    {
        [new PyString("userid")] = new PyInt(userId),
        [new PyString("role")] = new PyLong(role),
        [new PyString("address")] = new PyString(address),
        [new PyString("languageID")] = new PyString(languageId),
    });

    var payload = new PyTuple([
        new PyLong(sessionId),
        new PyLong(sessionType),
        initialState,
    ]);

    var body = new PyTuple([
        new PyInt(18), // SESSIONINITIALSTATENOTIFICATION (packet_types.h:85)
        source,
        dest,
        userId > 0 ? new PyInt(userId) : new PyNone(),
        payload,
        new PyNone(),
        new PyNone(),
    ]);

    var packet = new PyObject(false, "macho.SessionInitialStateNotification", body);
    var writer = new MarshalWriter();
    writer.WriteValue(packet);
    return writer.ToArray(includeHeader: true);
}

private static PyRep BuildServiceInfoCacheHint()
{
    var versionTuple = new PyTuple(
    [
        new PyLong(DateTimeOffset.UtcNow.ToFileTime()),
        new PyInt(1),
    ]);

    var args = new PyTuple(
    [
        new PyString("machoNet.serviceInfo"),
        new PyInt(1), // nodeID
        versionTuple,
    ]);

    return new PyObject(false, "util.CachedObject", args);
}

public static byte[] BuildGetInitValsReply(
    PyRep source,
    PyRep dest,
    long callId,
    PyRep? serverInfo = null,
    long? userId = null)
{

    var serviceInfo = new PyDict(new Dictionary<PyRep, PyRep>
    {
        [new PyString("machoNet")] = new PyString("client"),
        [new PyString("charUnboundMgr")] = new PyString("client"),
    });

    var initResult = new PyTuple(
    [
        BuildServiceInfoCacheHint(),
	serviceInfo,
    ]);

    return BuildCallReply(source, dest, callId, initResult, userId);
}


    public static byte[] BuildCallReply(
        PyRep source,
        PyRep dest,
        long callId,
        PyRep resultValue,
        long? userId = null)
    {
        var resultWriter = new MarshalWriter();
        resultWriter.WriteValue(resultValue);
        byte[] resultBytes = resultWriter.ToArray(includeHeader: false);

	// Service/Any source address (3-tuple: type 8, service, objectID)
        var replySource = new PyObject(
            false,
            "macho.MachoAddress",
            new PyTuple([
                new PyInt(8),
                new PyString("machoNet"),
                new PyNone(),
            ]));

        long effectiveUserId = userId ?? 0;
        long clientId = effectiveUserId > 0
            ? 1_000_000L * effectiveUserId + 888444
            : 0;

        // Client destination address (4-tuple: type 2, clientID, callID, service)
        var replyDest = new PyObject(
            false,
            "macho.MachoAddress",
            new PyTuple([
                new PyInt(2),
                new PyLong(clientId),
                new PyLong(callId),
                new PyNone(),
            ]));

        var payloadTuple = new PyTuple(
        [
            new PySubStream(resultBytes, resultValue),
        ]);

        var bodyTuple = new PyTuple(
        [
            new PyInt(7), // CALL_RSP
            replySource,
            replyDest,
            effectiveUserId > 0 ? new PyInt(effectiveUserId) : new PyNone(),
            payloadTuple,
            new PyNone(),
            new PyNone(),
        ]);

        var packet = new PyObject(false, "macho.CallRsp", bodyTuple);
        var writer = new MarshalWriter();
        writer.WriteValue(packet);
        return writer.ToArray();
    }

    private static PyObject BuildMachoAddress(
        int addressType,
        long objectId,
        long? callId = null,
        string? service = null)
    {
        PyRep slot2 = callId.HasValue ? new PyInt(callId.Value) : (service is not null ? new PyString(service) : new PyNone());
        PyRep slot3 = callId.HasValue && service is not null ? new PyString(service) : new PyNone();

        return new PyObject(
            false,
            "macho.MachoAddress",
            new PyTuple([new PyInt(addressType), new PyInt(objectId), slot2, slot3]));
    }

    public static bool TryExtractCall(
        PyRep root,
        out PyRep source,
        out PyRep dest,
        out long callId,
        out string methodName)
    {
        source = new PyNone();
        dest = new PyNone();
        callId = 0;
        methodName = string.Empty;

        if (root is not PyObject obj || obj.Args is not PyTuple args || args.Items.Count < 5)
            return false;

	long callIdValue = args.Items[3] switch
        {
            PyInt i when i.Value >= 0 => i.Value,
            PyLong l when l.Value >= 0 && l.Value <= long.MaxValue => (long)l.Value,
            _ => -1,
        };
        if (callIdValue < 0)
            return false;

        string? extracted = ExtractMethodName(args.Items[4]);
        if (string.IsNullOrEmpty(extracted))
            return false;

        source = args.Items[1];
        dest = args.Items[2];
	callId = callIdValue;
        methodName = extracted;
        return true;
    }

    private static PyDict BuildDefaultServerInfo()
    {
        var dict = new Dictionary<PyRep, PyRep>
        {
            [new PyString("macho_version")] = new PyFloat(1.0),
            [new PyString("boot_version")] = new PyFloat(7.31),
            [new PyString("boot_build")] = new PyInt(360229),
            [new PyString("boot_codename")] = new PyString("EVE-EVE-TRANQUILITY"),
            [new PyString("boot_region")] = new PyString("ccp"),
            [new PyString("cluster_usercount")] = new PyInt(1),
            [new PyString("proxy_nodeid")] = new PyInt(1),
            [new PyString("user_loginqueueposition")] = new PyInt(1),
        };
        return new PyDict(dict);
    }

    private static bool ContainsGetInitVals(PyRep node) => node switch
    {
        PyString s => s.Value == "GetInitVals",
        PySubStream sub => (sub.Decoded is not null && ContainsGetInitVals(sub.Decoded))
            || ContainsGetInitValsBytes(sub.RawData),
        PyTuple t => t.Items.Any(ContainsGetInitVals),
        PyList l => l.Items.Any(ContainsGetInitVals),
        PyObject o => ContainsGetInitVals(o.Args),
        _ => false,
    };

    private static bool ContainsGetInitValsBytes(byte[] raw)
    {
        if (raw.Length < 11)
            return false;

        return Encoding.Latin1.GetString(raw).Contains("GetInitVals", StringComparison.Ordinal);
    }

    public static bool TryExtractServiceCall(
        PyRep root,
        out PyRep source,
        out PyRep dest,
        out long callId,
        out string methodName)
    {
        source = new PyNone();
        dest = new PyNone();
        callId = 0;
        methodName = string.Empty;

        if (root is not PyObject obj || obj.Args is not PyTuple args || args.Items.Count < 5)
            return false;

	long callIdValue = args.Items[3] switch
        {
            PyInt i when i.Value >= 0 => i.Value,
            PyLong l when l.Value >= 0 && l.Value <= long.MaxValue => (long)l.Value,
            _ => -1,
        };
        if (callIdValue < 0)
            return false;

        methodName = ExtractMethodName(args.Items[4]) ?? string.Empty;
        if (string.IsNullOrEmpty(methodName))
            return false;

        source = args.Items[1];
        dest = args.Items[2];
	callId = callIdValue;
        return true;
    }

    public static string? ExtractMethodName(PyRep node) => node switch
    {
	PyString s when s.Value is "GetInitVals"
            or "GetCharactersToSelect"
            or "GetCharCreationInfo"
            or "GetCharNewExtraCreationInfo"
            or "MachoBindObject"
            or "GetStateAndConfig"
            or "GetRedeemTokens"
            or "SelectCharacterID" => s.Value,
        PySubStream sub => sub.Decoded is not null
            ? ExtractMethodName(sub.Decoded)
            : ExtractMethodNameFromBytes(sub.RawData),
        PyTuple t => t.Items.Select(ExtractMethodName).FirstOrDefault(m => m is not null),
        PyList l => l.Items.Select(ExtractMethodName).FirstOrDefault(m => m is not null),
        PyObject o => ExtractMethodName(o.Args),
        _ => null,
    };

    public static string? ExtractMethodNameFromBytes(byte[] raw)
    {
        if (raw.Length < 11)
            return null;

        string text = Encoding.Latin1.GetString(raw);
	string[] known =
        [
            "GetInitVals",
            "GetCharactersToSelect",
            "GetCharCreationInfo",
            "GetCharNewExtraCreationInfo",
            "MachoBindObject",
            "GetStateAndConfig",
            "GetRedeemTokens",
            "SelectCharacterID",
        ];

        return known.FirstOrDefault(m => text.Contains(m, StringComparison.Ordinal));
    }


private static PyDict BuildServiceInfoDict()
{
    var dict = new Dictionary<PyRep, PyRep>
    {
        [new PyString("machoNet")] = new PyNone(),
        [new PyString("charUnboundMgr")] = new PyNone(),
        [new PyString("userSvc")] = new PyNone(),
        [new PyString("clientStatsMgr")] = new PyNone(),
        [new PyString("infoGatheringMgr")] = new PyNone(),
        [new PyString("objectCaching")] = new PyNone(),
    };
    return new PyDict(dict);
}




}
