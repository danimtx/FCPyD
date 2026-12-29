using Fcpyd.Domain.Enums;

namespace Fcpyd.Domain.Entities;

/// <summary>
/// Entidad de usuario del sistema (Administrador, Operador o Socio).
/// Almacena credenciales hasheadas con BCrypt y PII cifrada con AES-256-GCM.
/// </summary>
public sealed class User
{
    public const int MaxFailedLoginAttempts = 5;
    public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

    public Guid Id { get; private set; }
    public string CiEncrypted { get; private set; } = string.Empty;
    public string? ComplementEncrypted { get; private set; }
    public string CiHash { get; private set; } = string.Empty;
    public string? EmailEncrypted { get; private set; }
    public string? EmailHash { get; private set; }
    public bool EmailVerified { get; private set; }
    public string PasswordHash { get; private set; } = string.Empty;
    public bool MustChangePassword { get; private set; } = true;
    public UserRole Role { get; private set; }
    public bool IsActive { get; private set; } = true;
    public int FailedLoginAttempts { get; private set; }
    public DateTime? LockedUntilUtc { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }

    private User() { }

    /// <summary>Crea una nueva cuenta de usuario con identificador UUID v7.</summary>
    public static User Create(
        string ciEncrypted,
        string? complementEncrypted,
        string ciHash,
        string? emailEncrypted,
        string? emailHash,
        bool emailVerified,
        string passwordHash,
        bool mustChangePassword,
        UserRole role,
        DateTime nowUtc)
    {
        return new User
        {
            Id = Guid.CreateVersion7(),
            CiEncrypted = ciEncrypted,
            ComplementEncrypted = complementEncrypted,
            CiHash = ciHash,
            EmailEncrypted = emailEncrypted,
            EmailHash = emailHash,
            EmailVerified = emailVerified,
            PasswordHash = passwordHash,
            MustChangePassword = mustChangePassword,
            Role = role,
            IsActive = true,
            FailedLoginAttempts = 0,
            LockedUntilUtc = null,
            CreatedAtUtc = nowUtc,
            UpdatedAtUtc = nowUtc
        };
    }

    /// <summary>Indica si el usuario se encuentra bloqueado temporalmente por intentos fallidos.</summary>
    public bool IsTemporarilyLocked(DateTime nowUtc) =>
        LockedUntilUtc.HasValue && LockedUntilUtc.Value > nowUtc;

    /// <summary>
    /// Registra un intento de login fallido. Si un bloqueo anterior ya venció, reinicia el contador primero.
    /// Al alcanzar 5 fallos consecutivos bloquea la cuenta por 15 minutos.
    /// </summary>
    public void RegisterFailedLogin(DateTime nowUtc)
    {
        if (LockedUntilUtc.HasValue && LockedUntilUtc.Value <= nowUtc)
        {
            FailedLoginAttempts = 0;
            LockedUntilUtc = null;
        }

        FailedLoginAttempts++;
        if (FailedLoginAttempts >= MaxFailedLoginAttempts)
        {
            LockedUntilUtc = nowUtc.Add(LockoutDuration);
        }

        UpdatedAtUtc = nowUtc;
    }

    /// <summary>Reinicia los contadores de bloqueo tras un inicio de sesión exitoso.</summary>
    public void RegisterSuccessfulLogin(DateTime nowUtc)
    {
        FailedLoginAttempts = 0;
        LockedUntilUtc = null;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>Completa el primer ingreso actualizando contraseña y opcionalmente el correo verificado.</summary>
    public void CompleteFirstLogin(
        string newPasswordHash,
        string? emailEncrypted,
        string? emailHash,
        DateTime nowUtc)
    {
        if (!EmailVerified && !string.IsNullOrWhiteSpace(emailEncrypted) && !string.IsNullOrWhiteSpace(emailHash))
        {
            EmailEncrypted = emailEncrypted;
            EmailHash = emailHash;
            EmailVerified = true;
        }

        PasswordHash = newPasswordHash;
        MustChangePassword = false;
        FailedLoginAttempts = 0;
        LockedUntilUtc = null;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>Actualiza la contraseña tras confirmar recuperación por OTP.</summary>
    public void ResetPassword(string newPasswordHash, DateTime nowUtc)
    {
        PasswordHash = newPasswordHash;
        MustChangePassword = false;
        FailedLoginAttempts = 0;
        LockedUntilUtc = null;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>Actualiza el C.I./complemento cifrados y su blind index (solo Administrador).</summary>
    public void UpdateIdentity(string ciEncrypted, string? complementEncrypted, string ciHash, DateTime nowUtc)
    {
        CiEncrypted = ciEncrypted;
        ComplementEncrypted = complementEncrypted;
        CiHash = ciHash;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>Actualiza el correo cifrado y su blind index (solo Administrador).</summary>
    public void UpdateEmail(string emailEncrypted, string emailHash, bool emailVerified, DateTime nowUtc)
    {
        EmailEncrypted = emailEncrypted;
        EmailHash = emailHash;
        EmailVerified = emailVerified;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>Desactiva la cuenta al procesar un retiro definitivo.</summary>
    public void Deactivate(DateTime nowUtc)
    {
        IsActive = false;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>Reactiva la cuenta al procesar un reingreso.</summary>
    public void Activate(DateTime nowUtc)
    {
        IsActive = true;
        FailedLoginAttempts = 0;
        LockedUntilUtc = null;
        UpdatedAtUtc = nowUtc;
    }
}
