using Fcpyd.Domain.Entities;
using Fcpyd.Domain.Enums;

namespace Fcpyd.Application.Ports.Services;

/// <summary>Puerto para envío de correos transaccionales OTP mediante Brevo.</summary>
public interface IEmailService
{
    Task SendOtpEmailAsync(
        string destinationEmail,
        string otpCode,
        OtpPurpose purpose,
        CancellationToken cancellationToken = default);
}

/// <summary>Motor reutilizable de generación, UPSERT y validación de códigos OTP.</summary>
public interface IOtpService
{
    /// <summary>Valida cooldown/límite horario, genera OTP de 6 dígitos y hace UPSERT en fila única.</summary>
    Task<string> GenerateAndStoreOtpAsync(
        Guid userId,
        OtpPurpose purpose,
        string destinationEmail,
        CancellationToken cancellationToken = default);

    /// <summary>Valida expiración (2 min), intentos (máx 5), correo destino y hash SHA-256 en tiempo constante.</summary>
    Task ValidateAndConsumeOtpAsync(
        Guid userId,
        OtpPurpose purpose,
        string otpCode,
        string? expectedDestinationEmail = null,
        CancellationToken cancellationToken = default);
}
