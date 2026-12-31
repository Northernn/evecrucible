using EveCrucible.Python;

namespace EveCrucible.Network;

public static class AuthVersionPacket
{
    public static byte[] Build(int version = 2)
    {
        var writer = new MarshalWriter();
        writer.WriteValue(new PyInt(version));
        return writer.ToArray();
    }
}
