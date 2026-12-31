using EveCrucible.Python;

namespace EveCrucible.Network;

public sealed record MachoCallContext(
    string Method,
    long CallId,
    PyRep Source,
    PyRep Dest,
    PyRep? Payload = null);
