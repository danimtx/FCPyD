namespace Fcpyd.Infrastructure.Options;

/// <summary>Configuración de generación y validación de tokens JWT y Refresh Tokens.</summary>
public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Secret { get; set; } = string.Empty;
    public string Issuer { get; set; } = "Fcpyd.Api";
    public string Audience { get; set; } = "Fcpyd.Web";
    public int AccessTokenMinutes { get; set; } = 15;
    public int RefreshTokenDays { get; set; } = 7;
}

/// <summary>Claves criptográficas para cifrado PII (AES-256-GCM) y Blind Indexes (HMAC-SHA256).</summary>
public sealed class SecurityOptions
{
    public const string SectionName = "Security";

    public string EncryptionMasterKey { get; set; } = string.Empty;
    public string BlindIndexKey { get; set; } = string.Empty;
}

/// <summary>Configuración de envío de correos transaccionales OTP mediante Brevo.</summary>
public sealed class BrevoOptions
{
    public const string SectionName = "Brevo";

    public string ApiKey { get; set; } = string.Empty;
    public string SenderEmail { get; set; } = string.Empty;
    public string SenderName { get; set; } = "FCPyD";
    public string BaseUrl { get; set; } = "https://api.brevo.com/v3/";
}
