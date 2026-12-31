using EveCrucible.Python;

namespace EveCrucible.Network;

public static class CryptoServerHandshakePacket
{
    // From evemu_Crucible/src/eve-common/EVE_Consts.h
    private static readonly byte[] MarshaledNone =
    [
        0x74, 0x04, 0x00, 0x00, 0x00, 0x4E, 0x6F, 0x6E, 0x65
    ];

    public static byte[] Build(
        int clusterUserCount,
        int queuePosition = 1,
        string serverChallenge = "",
        string imageServerUrl = "")
    {

var funcTuple = new PyTuple(
[
    new PyBuffer(MarshaledNone),
    new PyBool(false),
]);

        var context = new PyDict(new Dictionary<PyRep, PyRep>());

	var configVals = new PyDict(new Dictionary<PyRep, PyRep>
        {
            [new PyString("imageserverurl")] = new PyString(imageServerUrl),
        });

        var response = new PyDict(new Dictionary<PyRep, PyRep>
        {
            [new PyString("challenge_responsehash")] = new PyString("55087"),
            [new PyString("macho_version")] = new PyLong(320),
            [new PyString("boot_version")] = new PyFloat(7.31),
            [new PyString("boot_build")] = new PyInt(360229),
            [new PyString("boot_codename")] = new PyString("EVE-EVE-TRANQUILITY"),
            [new PyString("boot_region")] = new PyString("ccp"),
            [new PyString("cluster_usercount")] = new PyInt(clusterUserCount),
            [new PyString("proxy_nodeid")] = new PyInt(0xFFAA),
            [new PyString("user_logonqueueposition")] = new PyInt(queuePosition),
            [new PyString("config_vals")] = configVals,
        });

        var handshake = new PyTuple(
        [
            new PyString(serverChallenge),
            funcTuple,
            context,
            response,
        ]);

        var writer = new MarshalWriter();
        writer.WriteValue(handshake);
        return writer.ToArray();
    }
}
