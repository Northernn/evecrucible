using System.Security.Cryptography;
using System.Text;
using MySqlConnector;

namespace EveCrucible.Server;

public sealed class MariaDbAccountAuthenticator(
    string connectionString,
    bool autoAccount = false,
    long defaultRole = 7L) : IAccountAuthenticator
{
    public async Task<AccountAuthResult> AuthenticateAsync(string username, string passwordHash, CancellationToken ct)
    {
        string normalizedUsername = username.Trim();
        string normalizedHash = NormalizeHashForStorage(passwordHash);

        await using var conn = new MySqlConnection(connectionString);
        await conn.OpenAsync(ct);

        const string selectSql = """
            SELECT id, password_hash, role, banned
            FROM accounts
            WHERE LOWER(username) = LOWER(@username)
            LIMIT 1;
            """;

        long userId = 0;
        string? storedHash = null;
        long role = 0;
        bool banned = false;
        bool found = false;

        await using (var cmd = new MySqlCommand(selectSql, conn))
        {
            cmd.Parameters.AddWithValue("@username", normalizedUsername);
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            if (await reader.ReadAsync(ct))
            {
                found = true;
                userId = reader.GetInt64("id");
                storedHash = reader.GetString("password_hash");
                role = reader.GetInt64("role");
                banned = reader.GetBoolean("banned");
            }
        }

        if (!found)
        {
            if (!autoAccount)
                return new AccountAuthResult(false, 0, 0, "Account not found");

            const string insertSql = """
                INSERT INTO accounts (username, password_hash, role, banned)
                VALUES (@username, @password_hash, @role, 0);
                SELECT LAST_INSERT_ID();
                """;

            try
            {
                await using var insertCmd = new MySqlCommand(insertSql, conn);
                insertCmd.Parameters.AddWithValue("@username", normalizedUsername);
                insertCmd.Parameters.AddWithValue("@password_hash", normalizedHash);
                insertCmd.Parameters.AddWithValue("@role", defaultRole);

                object? scalar = await insertCmd.ExecuteScalarAsync(ct);
                userId = Convert.ToInt64(scalar);
                Console.WriteLine($"[AUTH] Auto-created '{normalizedUsername}' (userId={userId}, role={defaultRole})");
                return new AccountAuthResult(true, userId, defaultRole, "Auto-created");
            }
            catch (MySqlException ex) when (ex.ErrorCode == MySqlErrorCode.DuplicateKeyEntry)
            {
                // Concurrent login created the row; fall through to normal verification on next attempt or re-query.
                return new AccountAuthResult(false, 0, 0, "Account creation race; retry");
            }
        }

        if (banned)
            return new AccountAuthResult(false, userId, role, "Account banned");

        string normalizedStored = NormalizeHashForStorage(storedHash ?? string.Empty);
        if (!FixedTimeEqualsHex(normalizedStored, normalizedHash))
            return new AccountAuthResult(false, userId, role, "Password hash mismatch");

        return new AccountAuthResult(true, userId, role, "OK");
    }

    private static string NormalizeHashForStorage(string raw)
    {
        if (string.IsNullOrEmpty(raw))
            return string.Empty;

        // If already stored as hex (e.g. from a previous auto-created row), keep canonical uppercase hex.
        if (IsHexString(raw))
            return raw.ToUpperInvariant();

        byte[] bytes = Encoding.Latin1.GetBytes(raw);
        return Convert.ToHexString(bytes);
    }

    private static bool IsHexString(string value)
    {
        if (value.Length == 0 || (value.Length & 1) == 1)
            return false;

        foreach (char c in value)
        {
            bool isHex = (c >= '0' && c <= '9')
                || (c >= 'a' && c <= 'f')
                || (c >= 'A' && c <= 'F');
            if (!isHex)
                return false;
        }
        return true;
    }

    private static bool FixedTimeEqualsHex(string expected, string actual)
    {
        byte[] a = Encoding.ASCII.GetBytes(expected);
        byte[] b = Encoding.ASCII.GetBytes(actual);
        return a.Length == b.Length && CryptographicOperations.FixedTimeEquals(a, b);
    }
}
