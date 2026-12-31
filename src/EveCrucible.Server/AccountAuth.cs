namespace EveCrucible.Server;

public sealed record AccountAuthResult(
    bool IsAuthenticated,
    long UserId,
    long Role,
    string Reason);

public interface IAccountAuthenticator
{
    Task<AccountAuthResult> AuthenticateAsync(string username, string passwordHash, CancellationToken ct);
}
