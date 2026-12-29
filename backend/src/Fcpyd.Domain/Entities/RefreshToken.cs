namespace Fcpyd.Domain.Entities;

/// <summary>
/// Token de actualización (Refresh Token) rotativo almacenado como hash SHA-256.
/// </summary>
public sealed class RefreshToken
{
    public long Id { get; private set; }
    public Guid UserId { get; private set; }
    public string TokenHash { get; private set; } = string.Empty;
    public DateTime ExpiresAtUtc { get; private set; }
    public bool Revoked { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    private RefreshToken() { }

    public static RefreshToken Create(Guid userId, string tokenHash, DateTime expiresAtUtc, DateTime nowUtc)
    {
        return new RefreshToken
        {
            UserId = userId,
            TokenHash = tokenHash,
            ExpiresAtUtc = expiresAtUtc,
            Revoked = false,
            CreatedAtUtc = nowUtc
        };
    }

    public bool IsValid(DateTime nowUtc) => !Revoked && ExpiresAtUtc > nowUtc;

    public void Revoke() => Revoked = true;
}
