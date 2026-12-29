using Fcpyd.Application.DTOs.Auth;
using Fcpyd.Application.Ports.Persistence;
using Fcpyd.Application.Ports.Services;
using Fcpyd.Application.Validators;
using Fcpyd.Domain.Entities;
using Fcpyd.Domain.Enums;
using Fcpyd.Domain.Errors;
using Fcpyd.Domain.Exceptions;
using Fcpyd.Domain.ValueObjects;

namespace Fcpyd.Application.UseCases.Auth;

/// <summary>
/// Envía OTP por Brevo para verificar correo en el primer ingreso (solo cuando hasVerifiedEmail == false).
/// </summary>
public sealed class SendFirstLoginOtpUseCase
{
    private readonly ICurrentUserService _currentUser;
    private readonly IUserRepository _userRepository;
    private readonly IBlindIndexService _blindIndex;
    private readonly IOtpService _otpService;
    private readonly IEmailService _emailService;

    public SendFirstLoginOtpUseCase(
        ICurrentUserService currentUser,
        IUserRepository userRepository,
        IBlindIndexService blindIndex,
        IOtpService otpService,
        IEmailService emailService)
    {
        _currentUser = currentUser;
        _userRepository = userRepository;
        _blindIndex = blindIndex;
        _otpService = otpService;
        _emailService = emailService;
    }

    public async Task<SendOtpResponse> ExecuteAsync(SendFirstLoginOtpRequest request, CancellationToken cancellationToken = default)
    {
        var user = await _userRepository.GetByIdAsync(_currentUser.UserId, cancellationToken)
            ?? throw new DomainException(ErrorCatalog.Common.Unauthorized);

        if (!user.IsActive)
            throw new DomainException(ErrorCatalog.Auth.AccountInactive);

        if (!user.MustChangePassword)
            throw new DomainException(ErrorCatalog.Common.Forbidden, "Tu cuenta ya completó el primer ingreso.");

        if (user.EmailVerified)
            throw new DomainException(ErrorCatalog.Auth.EmailAlreadyVerified);

        var normalizedEmail = InputValidators.ValidateEmail(request.Email);
        var emailHash = _blindIndex.ComputeHash(normalizedEmail);

        if (await _userRepository.ExistsByEmailHashAsync(emailHash, excludeUserId: user.Id, cancellationToken))
            throw new DomainException(ErrorCatalog.Auth.EmailInUse);

        var otpCode = await _otpService.GenerateAndStoreOtpAsync(user.Id, OtpPurpose.VERIFICAR_EMAIL, normalizedEmail, cancellationToken);

        // Envío HTTP a Brevo fuera de transacciones abiertas
        await _emailService.SendOtpEmailAsync(normalizedEmail, otpCode, OtpPurpose.VERIFICAR_EMAIL, cancellationToken);

        return new SendOtpResponse(
            "Se envió un código de verificación a tu correo electrónico.",
            (int)OtpVerificationCode.ValidityDuration.TotalSeconds);
    }
}

/// <summary>
/// Completa el primer ingreso: si ya tiene correo verificado solo cambia contraseña;
/// si no, valida OTP + correo destino, guarda correo cifrado y actualiza contraseña en transacción ACID.
/// </summary>
public sealed class CompleteFirstLoginUseCase
{
    private readonly ICurrentUserService _currentUser;
    private readonly IUserRepository _userRepository;
    private readonly IRefreshTokenRepository _refreshTokenRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IOtpService _otpService;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IPiiEncryptionService _piiEncryption;
    private readonly IBlindIndexService _blindIndex;
    private readonly ITokenHashService _tokenHash;
    private readonly IJwtTokenGenerator _jwtGenerator;
    private readonly IDateTimeProvider _clock;

    public CompleteFirstLoginUseCase(
        ICurrentUserService currentUser,
        IUserRepository userRepository,
        IRefreshTokenRepository refreshTokenRepository,
        IUnitOfWork unitOfWork,
        IOtpService otpService,
        IPasswordHasher passwordHasher,
        IPiiEncryptionService piiEncryption,
        IBlindIndexService blindIndex,
        ITokenHashService tokenHash,
        IJwtTokenGenerator jwtGenerator,
        IDateTimeProvider clock)
    {
        _currentUser = currentUser;
        _userRepository = userRepository;
        _refreshTokenRepository = refreshTokenRepository;
        _unitOfWork = unitOfWork;
        _otpService = otpService;
        _passwordHasher = passwordHasher;
        _piiEncryption = piiEncryption;
        _blindIndex = blindIndex;
        _tokenHash = tokenHash;
        _jwtGenerator = jwtGenerator;
        _clock = clock;
    }

    public async Task<CompleteFirstLoginResponse> ExecuteAsync(
        CompleteFirstLoginRequest request,
        CancellationToken cancellationToken = default)
    {
        var user = await _userRepository.GetByIdAsync(_currentUser.UserId, cancellationToken)
            ?? throw new DomainException(ErrorCatalog.Common.Unauthorized);

        if (!user.IsActive)
            throw new DomainException(ErrorCatalog.Auth.AccountInactive);

        if (!user.MustChangePassword)
            throw new DomainException(ErrorCatalog.Common.Forbidden, "Tu cuenta ya completó el primer ingreso.");

        InputValidators.ValidateNewPassword(request.NewPassword);

        string? encryptedEmail = null;
        string? emailHash = null;

        if (!user.EmailVerified)
        {
            var fieldErrors = new Dictionary<string, string[]>();
            if (string.IsNullOrWhiteSpace(request.Email))
                fieldErrors["email"] = ["El correo electrónico es obligatorio para cuentas sin correo verificado."];
            if (string.IsNullOrWhiteSpace(request.OtpCode))
                fieldErrors["otpCode"] = ["El código OTP es obligatorio para verificar tu correo electrónico."];

            if (fieldErrors.Count > 0)
                throw new DomainException(ErrorCatalog.Common.ValidationFailed, validationErrors: fieldErrors);

            var normalizedEmail = InputValidators.ValidateEmail(request.Email);
            var otpCode = InputValidators.ValidateOtpCode(request.OtpCode);

            // Valida OTP y verifica coincidencia exacta con el correo destino
            await _otpService.ValidateAndConsumeOtpAsync(
                user.Id,
                OtpPurpose.VERIFICAR_EMAIL,
                otpCode,
                expectedDestinationEmail: normalizedEmail,
                cancellationToken);

            emailHash = _blindIndex.ComputeHash(normalizedEmail);
            if (await _userRepository.ExistsByEmailHashAsync(emailHash, excludeUserId: user.Id, cancellationToken))
                throw new DomainException(ErrorCatalog.Auth.EmailInUse);

            encryptedEmail = _piiEncryption.Encrypt(normalizedEmail);
        }

        var nowUtc = _clock.UtcNow;
        var newHash = _passwordHasher.Hash(request.NewPassword);

        return await _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            user.CompleteFirstLogin(newHash, encryptedEmail, emailHash, nowUtc);
            await _refreshTokenRepository.RevokeAllByUserIdAsync(user.Id, ct);

            var (accessToken, expiresInSeconds) = _jwtGenerator.GenerateAccessToken(user);
            var (rawRefresh, refreshExpiresAt) = _jwtGenerator.GenerateRefreshToken(nowUtc);
            var refreshHash = _tokenHash.ComputeSha256Hex(rawRefresh);

            await _refreshTokenRepository.AddAsync(
                RefreshToken.Create(user.Id, refreshHash, refreshExpiresAt, nowUtc),
                ct);

            await _unitOfWork.SaveChangesAsync(ct);

            return new CompleteFirstLoginResponse(
                "Cuenta activada y contraseña actualizada correctamente.",
                accessToken,
                expiresInSeconds,
                rawRefresh);
        }, cancellationToken);
    }
}

/// <summary>
/// Solicita OTP de recuperación de contraseña (público, anti-enumeración) y registra auditoría.
/// </summary>
public sealed class SendPasswordResetOtpUseCase
{
    private const string GenericResponseMessage =
        "Si los datos coinciden con una cuenta verificada, enviamos un código de recuperación a tu correo.";

    private readonly IUserRepository _userRepository;
    private readonly IPasswordResetAuditRepository _auditRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IBlindIndexService _blindIndex;
    private readonly IPiiEncryptionService _piiEncryption;
    private readonly IOtpService _otpService;
    private readonly IEmailService _emailService;
    private readonly ICurrentUserService _currentUser;
    private readonly IDateTimeProvider _clock;

    public SendPasswordResetOtpUseCase(
        IUserRepository userRepository,
        IPasswordResetAuditRepository auditRepository,
        IUnitOfWork unitOfWork,
        IBlindIndexService blindIndex,
        IPiiEncryptionService piiEncryption,
        IOtpService otpService,
        IEmailService emailService,
        ICurrentUserService currentUser,
        IDateTimeProvider clock)
    {
        _userRepository = userRepository;
        _auditRepository = auditRepository;
        _unitOfWork = unitOfWork;
        _blindIndex = blindIndex;
        _piiEncryption = piiEncryption;
        _otpService = otpService;
        _emailService = emailService;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task<SendOtpResponse> ExecuteAsync(
        SendPasswordResetOtpRequest request,
        CancellationToken cancellationToken = default)
    {
        var identity = CarnetIdentidad.Create(request.Ci, request.Complement);
        var normalizedEmail = InputValidators.ValidateEmail(request.Email);

        var ciHash = _blindIndex.ComputeHash(identity.ToBlindIndexInput());
        var emailHash = _blindIndex.ComputeHash(normalizedEmail);

        var user = await _userRepository.GetByCiHashAsync(ciHash, cancellationToken);

        // Respuesta genérica anti-enumeración si no coincide usuario, está inactivo o correo no verificado
        if (user is not null &&
            user.IsActive &&
            user.EmailVerified &&
            !string.IsNullOrWhiteSpace(user.EmailHash) &&
            string.Equals(user.EmailHash, emailHash, StringComparison.Ordinal))
        {
            var otpCode = await _otpService.GenerateAndStoreOtpAsync(
                user.Id,
                OtpPurpose.RESET_PASSWORD,
                normalizedEmail,
                cancellationToken);

            var audit = PasswordResetAudit.Create(
                user.Id,
                _piiEncryption.Encrypt(normalizedEmail),
                _currentUser.ClientIpAddress,
                _clock.UtcNow);

            await _auditRepository.AddAsync(audit, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            await _emailService.SendOtpEmailAsync(normalizedEmail, otpCode, OtpPurpose.RESET_PASSWORD, cancellationToken);
        }

        return new SendOtpResponse(
            GenericResponseMessage,
            (int)OtpVerificationCode.ValidityDuration.TotalSeconds);
    }
}

/// <summary>
/// Confirma la recuperación de contraseña validando OTP, actualizando password,
/// revocando todos los refresh_tokens y marcando la auditoría como completada.
/// </summary>
public sealed class ConfirmPasswordResetUseCase
{
    private readonly IUserRepository _userRepository;
    private readonly IRefreshTokenRepository _refreshTokenRepository;
    private readonly IPasswordResetAuditRepository _auditRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IBlindIndexService _blindIndex;
    private readonly IOtpService _otpService;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IDateTimeProvider _clock;

    public ConfirmPasswordResetUseCase(
        IUserRepository userRepository,
        IRefreshTokenRepository refreshTokenRepository,
        IPasswordResetAuditRepository auditRepository,
        IUnitOfWork unitOfWork,
        IBlindIndexService blindIndex,
        IOtpService otpService,
        IPasswordHasher passwordHasher,
        IDateTimeProvider clock)
    {
        _userRepository = userRepository;
        _refreshTokenRepository = refreshTokenRepository;
        _auditRepository = auditRepository;
        _unitOfWork = unitOfWork;
        _blindIndex = blindIndex;
        _otpService = otpService;
        _passwordHasher = passwordHasher;
        _clock = clock;
    }

    public async Task<MessageResponse> ExecuteAsync(
        ConfirmPasswordResetRequest request,
        CancellationToken cancellationToken = default)
    {
        var identity = CarnetIdentidad.Create(request.Ci, request.Complement);
        var otpCode = InputValidators.ValidateOtpCode(request.OtpCode);
        InputValidators.ValidateNewPassword(request.NewPassword);

        var ciHash = _blindIndex.ComputeHash(identity.ToBlindIndexInput());
        var user = await _userRepository.GetByCiHashAsync(ciHash, cancellationToken);

        if (user is null || !user.IsActive || !user.EmailVerified)
            throw new DomainException(ErrorCatalog.Auth.OtpInvalid);

        await _otpService.ValidateAndConsumeOtpAsync(
            user.Id,
            OtpPurpose.RESET_PASSWORD,
            otpCode,
            expectedDestinationEmail: null,
            cancellationToken);

        var nowUtc = _clock.UtcNow;
        var newHash = _passwordHasher.Hash(request.NewPassword);

        await _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            user.ResetPassword(newHash, nowUtc);
            await _refreshTokenRepository.RevokeAllByUserIdAsync(user.Id, ct);

            var pendingAudit = await _auditRepository.GetLatestPendingByUserIdAsync(user.Id, ct);
            pendingAudit?.MarkCompleted(nowUtc);

            await _unitOfWork.SaveChangesAsync(ct);
        }, cancellationToken);

        return new MessageResponse("Contraseña restablecida correctamente. Ya puedes iniciar sesión.");
    }
}
