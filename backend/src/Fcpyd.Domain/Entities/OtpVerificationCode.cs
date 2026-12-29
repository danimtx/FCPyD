using Fcpyd.Domain.Enums;

namespace Fcpyd.Domain.Entities;

/// <summary>
/// Código OTP almacenado en fila única por (usuario_id, proposito) con validez de 2 minutos.
/// </summary>
public sealed class OtpVerificationCode
{
    public const int MaxVerificationAttempts = 5;
    public const int MaxSendsPerHour = 3;
    public static readonly TimeSpan ValidityDuration = TimeSpan.FromMinutes(2);
    public static readonly TimeSpan ResendCooldown = TimeSpan.FromMinutes(2);
    public static readonly TimeSpan HourlyWindow = TimeSpan.FromHours(1);

    public long Id { get; private set; }
    public Guid UserId { get; private set; }
    public OtpPurpose Purpose { get; private set; }
    public string DestinationEmailEncrypted { get; private set; } = string.Empty;
    public string CodeHash { get; private set; } = string.Empty;
    public DateTime SentAtUtc { get; private set; }
    public DateTime ExpiresAtUtc { get; private set; }
    public bool Used { get; private set; }
    public int FailedAttempts { get; private set; }
    public int SendsLastHour { get; private set; } = 1;
    public DateTime HourWindowStartUtc { get; private set; }

    private OtpVerificationCode() { }

    public static OtpVerificationCode Create(
        Guid userId,
        OtpPurpose purpose,
        string destinationEmailEncrypted,
        string codeHash,
        DateTime nowUtc)
    {
        return new OtpVerificationCode
        {
            UserId = userId,
            Purpose = purpose,
            DestinationEmailEncrypted = destinationEmailEncrypted,
            CodeHash = codeHash,
            SentAtUtc = nowUtc,
            ExpiresAtUtc = nowUtc.Add(ValidityDuration),
            Used = false,
            FailedAttempts = 0,
            SendsLastHour = 1,
            HourWindowStartUtc = nowUtc
        };
    }

    /// <summary>Verifica si el cooldown de 2 minutos desde el último envío sigue activo.</summary>
    public bool IsCooldownActive(DateTime nowUtc) => SentAtUtc.Add(ResendCooldown) > nowUtc;

    /// <summary>Verifica si alcanzó el tope de 3 envíos dentro de la ventana móvil de 1 hora.</summary>
    public bool IsHourlyLimitExceeded(DateTime nowUtc)
    {
        if (HourWindowStartUtc.Add(HourlyWindow) <= nowUtc)
            return false;

        return SendsLastHour >= MaxSendsPerHour;
    }

    /// <summary>Actualiza la fila única con un nuevo código OTP (semántica UPSERT).</summary>
    public void RefreshCode(string destinationEmailEncrypted, string newCodeHash, DateTime nowUtc)
    {
        if (HourWindowStartUtc.Add(HourlyWindow) <= nowUtc)
        {
            HourWindowStartUtc = nowUtc;
            SendsLastHour = 1;
        }
        else
        {
            SendsLastHour++;
        }

        DestinationEmailEncrypted = destinationEmailEncrypted;
        CodeHash = newCodeHash;
        SentAtUtc = nowUtc;
        ExpiresAtUtc = nowUtc.Add(ValidityDuration);
        Used = false;
        FailedAttempts = 0;
    }

    public bool IsExpired(DateTime nowUtc) => nowUtc > ExpiresAtUtc;
    public bool HasExceededAttempts() => FailedAttempts >= MaxVerificationAttempts;
    public void RegisterFailedAttempt() => FailedAttempts++;
    public void MarkAsUsed() => Used = true;
}
