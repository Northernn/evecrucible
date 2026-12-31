using System.IO.Compression;
using EveCrucible.Python;

namespace EveCrucible.Network;

public static class FrameDecoder
{
    public static string DecodeForLog(byte[] payload, IReadOnlyList<string>? stringTable = null)
    {
        IReadOnlyList<string> effectiveTable = stringTable ?? MarshalStringTable.Default;
        byte[] data = payload;

        if (payload.Length >= 2 && payload[0] == 0x78)
        {
            try
            {
                using var input = new MemoryStream(payload);
                using var zlib = new ZLibStream(input, CompressionMode.Decompress);
                using var output = new MemoryStream();
                zlib.CopyTo(output);
                data = output.ToArray();
            }
            catch (Exception ex)
            {
                return $"[ZLIB ERR: {ex.Message}] hex={Convert.ToHexString(payload.AsSpan(0, Math.Min(32, payload.Length)))}";
            }
        }

        try
        {
            var root = new MarshalReader(data, effectiveTable).ReadRoot();
            return PyRepFormatter.Format(root);
        }
        catch (Exception ex)
        {
            return $"[MARSHAL ERR: {ex.Message}] hex={Convert.ToHexString(data.AsSpan(0, Math.Min(32, data.Length)))}";
        }
    }


    public static bool TryDecodeRoot(
        byte[] payload,
        out PyRep? root,
        out string? error,
        IReadOnlyList<string>? stringTable = null)
    {
        root = null;
        error = null;
        IReadOnlyList<string> effectiveTable = stringTable ?? MarshalStringTable.Default;
        byte[] data = payload;

        if (payload.Length >= 2 && payload[0] == 0x78)
        {
            try
            {
                using var input = new MemoryStream(payload);
                using var zlib = new ZLibStream(input, CompressionMode.Decompress);
                using var output = new MemoryStream();
                zlib.CopyTo(output);
                data = output.ToArray();
            }
            catch (Exception ex)
            {
                error = $"ZLIB: {ex.Message}";
                return false;
            }
        }

        try
        {
            root = new MarshalReader(data, effectiveTable).ReadRoot();
            return true;
        }
        catch (Exception ex)
        {
            error = $"MARSHAL: {ex.Message}";
            return false;
        }
    }


}
