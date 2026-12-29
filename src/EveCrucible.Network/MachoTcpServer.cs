using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;

namespace EveCrucible.Network;

public sealed class MachoTcpServer(
    IPAddress address,
    int port,
    Func<NetworkStream, CancellationToken, Task>? onClientConnected = null,
    Func<NetworkStream, CancellationToken, Task>? onPlaceboReceived = null,
    Func<NetworkStream, CancellationToken, Task>? onQueueCheckReceived = null)
{
    private readonly TcpListener _listener = new(address, port);
    private int _activeClients;
    public int ActiveClients => Volatile.Read(ref _activeClients);

    public async Task RunAsync(CancellationToken ct)
    {
        _listener.Start();
        Console.WriteLine($"Listening on {_listener.LocalEndpoint}");

        try
        {
            while (!ct.IsCancellationRequested)
            {
                var client = await _listener.AcceptTcpClientAsync(ct);
                _ = Task.Run(() => HandleClientAsync(client, ct), ct);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Clean shutdown requested.
        }
        finally
        {
            _listener.Stop();
        }
    }

    private async Task HandleClientAsync(TcpClient client, CancellationToken ct)
    {
        Interlocked.Increment(ref _activeClients);
        try
        {
            using var _ = client;
            client.NoDelay = true;
            await using var stream = client.GetStream();
            Console.WriteLine($"[CONN] {client.Client.RemoteEndPoint}");

            string? vipKey = null;

            try
            {
                if (onClientConnected is not null)
                    await onClientConnected(stream, ct);

                var lenBuf = new byte[4];
                while (!ct.IsCancellationRequested)
                {
                    if (!await ReadExactAsync(stream, lenBuf, ct))
                    {
                        Console.WriteLine($"[EOF] {client.Client.RemoteEndPoint} closed before next header");
                        break;
                    }

                    int length = BinaryPrimitives.ReadInt32LittleEndian(lenBuf);
                    if (length <= 0 || length > 16 * 1024 * 1024)
                        throw new InvalidDataException($"Invalid frame length: {length}");

                    var payload = new byte[length];
                    if (!await ReadExactAsync(stream, payload, ct))
                    {
                        Console.WriteLine($"[EOF] {client.Client.RemoteEndPoint} closed mid-payload ({length}B)");
                        break;
                    }

                    Console.WriteLine($"[RX {length}B]");
                    var logged = FrameDecoder.DecodeForLog(payload);
                    Console.WriteLine(logged);

		    var (handled, updatedVipKey) = await TryHandleHandshakeLogAsync(
		        stream, logged, vipKey, onPlaceboReceived, onQueueCheckReceived, ct);
		    vipKey = updatedVipKey;
		    if (handled)
		        continue;
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                // Clean shutdown requested.
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[CLIENT ERR] {ex.Message}");
            }
        }
        finally
        {
            Interlocked.Decrement(ref _activeClients);
        }
    }



private static async Task<(bool Handled, string? VipKey)> TryHandleHandshakeLogAsync(
    NetworkStream stream,
    string logged,
    string? vipKey,
    Func<NetworkStream, CancellationToken, Task>? onPlaceboReceived,
    Func<NetworkStream, CancellationToken, Task>? onQueueCheckReceived,
    CancellationToken ct)
{
    if (logged.Contains("\"QC\"", StringComparison.Ordinal))
    {
        Console.WriteLine("[QC]");
        if (onQueueCheckReceived is not null)
            await onQueueCheckReceived(stream, ct);
        return (true, vipKey);
    }

    if (logged.Contains("\"VK\"", StringComparison.Ordinal))
    {
        var lines = logged.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        for (int i = 0; i < lines.Length - 1; i++)
        {
            if (lines[i] == "\"VK\"")
            {
                var parsedKey = lines[i + 1].Trim('"');
                Console.WriteLine($"[VK] vipKey={parsedKey}");
                return (true, parsedKey);
            }
        }
    }

    if (logged.Contains("\"placebo\"", StringComparison.Ordinal))
    {
        Console.WriteLine("[PLACEBO]");
        if (onPlaceboReceived is not null)
            await onPlaceboReceived(stream, ct);
        return (true, vipKey);
    }

    return (false, vipKey);
}

    private static async Task<bool> ReadExactAsync(NetworkStream stream, byte[] buffer, CancellationToken ct)
    {
        int offset = 0;
        while (offset < buffer.Length)
        {
            int read = await stream.ReadAsync(buffer.AsMemory(offset), ct);
            if (read == 0)
                return false;
            offset += read;
        }
        return true;
    }
}
