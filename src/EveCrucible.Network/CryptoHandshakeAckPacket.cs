using System.Numerics;
using EveCrucible.Python;

namespace EveCrucible.Network;

public static class CryptoHandshakeAckPacket
{
    public static byte[] Build(
        long userId,
        long clientId,
        long sessionId,
        string address,
        string languageId = "EN")
    {
        var sessionInit = new PyDict(new Dictionary<PyRep, PyRep>
        {
            [new PyString("languageID")] = new PyString(languageId),
            [new PyString("userid")] = new PyInt(userId),
            [new PyString("maxSessionTime")] = new PyNone(),
            [new PyString("userType")] = new PyInt(27), // Acct::Type::Mammon in evemu
            [new PyString("role")] = new PyLong(new BigInteger(0x1 | 0x2 | 0x4)), // PLAYER | NEWBIE | LOGIN
            [new PyString("address")] = new PyString(address),
            [new PyString("inDetention")] = new PyNone(),
        });

        // Client.cpp:2509 leaves ack.sessionID = 0 during handshake
        var ack = new PyDict(new Dictionary<PyRep, PyRep>
        {
            [new PyString("live_updates")] = new PyList([]),
            [new PyString("session_init")] = sessionInit,
            [new PyString("sessionID")] = new PyLong(BigInteger.Zero),
            [new PyString("client_hash")] = new PyNone(),
            [new PyString("user_clientid")] = new PyLong(new BigInteger(clientId)),
        });

        var writer = new MarshalWriter();
        writer.WriteValue(ack);
        return writer.ToArray();
    }
}
