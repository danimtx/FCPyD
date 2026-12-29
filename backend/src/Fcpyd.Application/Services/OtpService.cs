using System.Security.Cryptography;
using Fcpyd.Application.Ports.Persistence;
using Fcpyd.Application.Ports.Services;
using Fcpyd.Domain.Entities;
using Fcpyd.Domain.Enums;
using Fcpyd.Domain.Errors;
using Fcpyd.Domain.Exceptions;

namespace Fcpyd.Application.Services;

/// <summary>
/// Servicio reutilizable de OTP con fila única por (usuario_id, proposito),
/// cooldown de 2 min, tope de 3 envíos/hora, validez de 2 min y máx. 5 intentos.
/// </summary>
public sealed class OtpService : IOtpService
{
    private readonly IOtpRepository _otpRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IPiiEncryptionService _piiEncryption;
    private readonly ITokenHashService _tokenHashService;
    private readonly IDateTimeProvider _dateTimeProvider;

    public OtpService(
        IOtpRepository otpRepository,
        IUnitOfWork unitOfWork,
        IPiiEncryptionService piiEncryption,
        ITokenHashService tokenHashService,
        IDateTimeProvider dateTimeProvider)
    {
        _otpRepository = otpRepository;
        _unitOfWork = unitOfWork;
        _piiEncryption = piiEncryption;
        _tokenHashService = tokenHashService;
        _dateTimeProvider = dateTimeProvider;
    }

    public async Task<string> GenerateAndStoreOtpAsync(
        Guid userId,
        OtpPurpose purpose,
        string destinationEmail,
        CancellationToken cancellationToken = default)
    {
        var nowUtc = _dateTimeProvider.UtcNow;
        var existing = await _otpRepository.GetByUserAndPurposeAsync(userId, purpose, cancellationToken);

        if (existing is not null)
        {
            if (existing.IsCooldownActive(nowUtc))
            {
                throw new DomainException(ErrorCatalog.Auth.OtpCooldownActive);
            }

            if (existing.IsHourlyLimitExceeded(nowUtc))
            {
                throw new DomainException(ErrorCatalog.Auth.OtpHourlyLimitExceeded);
            }
        }

        var rawOtp = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
        var otpHash = _tokenHashService.ComputeSha256Hex(rawOtp);
        var normalizedEmail = destinationEmail.Trim().ToLowerInvariant();
        var encryptedEmail = _piiEncryption.Encrypt(normalizedEmail);

        if (existing is null)
        {
            var created = OtpVerificationCode.Create(userId, purpose, encryptedEmail, otpHash, nowUtc);
            await _otpRepository.UpsertAsync(created, cancellationToken);
        }
        else
        {
            existing.RefreshCode(encryptedEmail, otpHash, nowUtc);
            await _otpRepository.UpsertAsync(existing, cancellationToken);
        }

        return rawOtp;
    }

    public async Task ValidateAndConsumeOtpAsync(
        Guid userId,
        OtpPurpose purpose,
        string otpCode,
        string? expectedDestinationEmail = null,
        CancellationToken cancellationToken = default)
    {
        var nowUtc = _dateTimeProvider.UtcNow;
        var otp = await _otpRepository.GetByUserAndPurposeAsync(userId, purpose, cancellationToken);

        if (otp is null || otp.Used)
        {
            throw new DomainException(ErrorCatalog.Auth.OtpInvalid);
        }

        if (otp.IsExpired(nowUtc))
        {
            throw new DomainException(ErrorCatalog.Auth.OtpExpired);
        }

        if (otp.HasExceededAttempts())
        {
            throw new DomainException(ErrorCatalog.Auth.OtpMaxAttempts);
        }

        // Blindaje anti-suplantación: el correo enviado en first-login/complete debe coincidir con el destino del OTP
        if (!string.IsNullOrWhiteSpace(expectedDestinationEmail))
        {
            var storedEmail = _piiEncryption.Decrypt(otp.DestinationEmailEncrypted).Trim().ToLowerInvariant();
            if (!string.Equals(storedEmail, expectedDestinationEmail.Trim().ToLowerInvariant(), StringComparison.Ordinal))
            {
                otp.RegisterFailedAttempt();
                await _unitOfWork.SaveChangesAsync(cancellationToken);

                if (otp.HasExceededAttempts())
                    throw new DomainException(ErrorCatalog.Auth.OtpMaxAttempts);

                throw new DomainException(ErrorCatalog.Auth.OtpInvalid);
            }
        }

        var incomingHash = _tokenHashService.ComputeSha256Hex(otpCode.Trim());
        if (!_tokenHashService.FixedTimeEqualsHex(incomingHash, otp.CodeHash))
        {
            otp.RegisterFailedAttempt();
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            if (otp.HasExceededAttempts())
            {
                throw new DomainException(ErrorCatalog.Auth.OtpMaxAttempts);
            }

            throw new DomainException(ErrorCatalog.Auth.OtpInvalid);
        }

        otp.MarkAsUsed();
        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
