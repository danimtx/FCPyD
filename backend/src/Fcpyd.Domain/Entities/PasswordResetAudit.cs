namespace Fcpyd.Domain.Entities;

/// <summary>
/// Registro de auditoría de solicitudes de recuperación de contraseña por correo.
/// </summary>
public sealed class PasswordResetAudit
{
    public long Id { get; private set; }
    public Guid UserId { get; private set; }
    public string EmailUsedEncrypted { get; private set; } = string.Empty;
    public string? OriginIp { get; private set; }
    public bool Completed { get; private set; }
    public DateTime RequestedAtUtc { get; private set; }
    public DateTime? CompletedAtUtc { get; private set; }

    private PasswordResetAudit() { }

    public static PasswordResetAudit Create(
        Guid userId,
        string emailUsedEncrypted,
        string? originIp,
        DateTime nowUtc)
    {
        return new PasswordResetAudit
        {
            UserId = userId,
            EmailUsedEncrypted = emailUsedEncrypted,
            OriginIp = originIp,
            Completed = false,
            RequestedAtUtc = nowUtc,
            CompletedAtUtc = null
        };
    }

    public void MarkCompleted(DateTime nowUtc)
    {
        Completed = true;
        CompletedAtUtc = nowUtc;
    }
}
