using EveCrucible.Python;

namespace EveCrucible.Server;

public static class PlaceboAckPacket
{
    public static byte[] Build()
    {
        var writer = new MarshalWriter();
        writer.WriteValue(new PyString("OK CC"));
	return writer.ToArray(includeHeader: true);
    }
}
