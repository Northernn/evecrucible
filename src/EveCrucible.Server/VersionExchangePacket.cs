using EveCrucible.Common;
using EveCrucible.Python;

namespace EveCrucible.Server;

public static class VersionExchangePacket
{
    public static byte[] Build() => Build(null);

    public static byte[] Build(int? userCount)
    {
        var payload = new PyTuple(
        [
            new PyInt(CrucibleVersion.Birthday),
            new PyInt(CrucibleVersion.MachoVersion),
            new PyInt(userCount ?? CrucibleVersion.UserCount),
            new PyFloat(CrucibleVersion.VersionNumber),
            new PyInt(CrucibleVersion.BuildVersion),
            new PyString(CrucibleVersion.ProjectVersion),
            new PyNone()
        ]);

        var writer = new MarshalWriter();
        writer.WriteValue(payload);
	return writer.ToArray(includeHeader: true);
    }
}
