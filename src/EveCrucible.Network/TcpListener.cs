using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;

namespace EveCrucible.Network;

public sealed class MachoTcpServer(IPAddress address, int port)
{
    private readonly TcpListener _listener = new(address, port);

    public async Task RunAsync(CancellationToken ct)
    {
        _listener.Start();
        Console.WriteLine($"Listening on {_listener.LocalEndpoint}");

        while (!ct.IsCancellationRequested)
        {
            var client = await _listener.AcceptTcpClientAsync(ct);
            _ = Task.Run(() => HandleClientAsync(client, ct), ct);
        }
    }

    private static async Task HandleClientAsync(TcpClient client, CancellationToken ct)
    {
        using var _ = client;
        client.NoDelay = true;
        await using var stream = client.GetStream();

        var lenBuf = new byte[4];
        while (!ct.IsCancellationRequested)
        {
            if (!await ReadExactAsync(stream, lenBuf, ct))
                break;

            int length = BinaryPrimitives.ReadInt32LittleEndian(lenBuf);
            if (length <= 0 || length > 16 * 1024 * 1024)
                throw new InvalidDataException($"Invalid frame length: {length}");

            var payload = new byte[length];
            if (!await ReadExactAsync(stream, payload, ct))
                break;

            Console.WriteLine($"[RX {length}B] {Convert.ToHexString(payload.AsSpan(0, Math.Min(32, length)))}");
        }
    }

    private static async Task<bool> ReadExactAsync(NetworkStream stream, byte[] buffer, CancellationToken ct)
    {
        int offset = 0;
        while (offset < buffer.Length)
        {
            int read = await stream.ReadAsync(buffer.AsMemory(offset), ct);
            if (read == 0) return false;
            offset += read;
        }
        return true;
    }
}
