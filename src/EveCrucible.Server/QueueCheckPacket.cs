using EveCrucible.Python;

namespace EveCrucible.Server;

public static class QueueCheckPacket
{
    public static byte[] Build(int queuePosition = 0)
    {
        var writer = new MarshalWriter();
        writer.WriteValue(new PyInt(queuePosition));
        return writer.ToArray();
    }
}
