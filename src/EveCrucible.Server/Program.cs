using System.Net;
using EveCrucible.Network;
using EveCrucible.Server;

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cts.Cancel();
};

MachoTcpServer? server = null;
server = new MachoTcpServer(
    IPAddress.Any,
    26000,
    async (stream, token) =>
    {
        int count = server?.ActiveClients ?? 0;
        byte[] frame = VersionExchangePacket.Build(count);
        await MachoFrameWriter.WriteFrameAsync(stream, frame, token);
#if DEBUG
        Console.WriteLine($"[TX VersionExchange {frame.Length}B users={count}]");
#endif
    },
    static async (stream, token) =>
    {
        byte[] ack = PlaceboAckPacket.Build();
        await MachoFrameWriter.WriteFrameAsync(stream, ack, token);
#if DEBUG
        Console.WriteLine($"[TX PlaceboAck {ack.Length}B]");
#endif
    },
    async (stream, token) =>
    {
        byte[] qc = QueueCheckPacket.Build(1);
        await MachoFrameWriter.WriteFrameAsync(stream, qc, token);
#if DEBUG
        Console.WriteLine($"[TX QueueCheck {qc.Length}B pos=1]");
#endif

        int count = server?.ActiveClients ?? 0;
        byte[] version = VersionExchangePacket.Build(count);
        await MachoFrameWriter.WriteFrameAsync(stream, version, token);
#if DEBUG
        Console.WriteLine($"[TX VersionExchange {version.Length}B users={count}]");
#endif
    });

await server.RunAsync(cts.Token);
