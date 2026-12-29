using Fcpyd.Application.DTOs.Auth;
using Fcpyd.Application.Ports.Persistence;
using Fcpyd.Application.Ports.Services;
using Fcpyd.Application.Services;
using Fcpyd.Application.UseCases.Auth;
using Fcpyd.Domain.Entities;
using Fcpyd.Domain.Enums;
using Fcpyd.Domain.Errors;
using Fcpyd.Domain.Exceptions;
using Moq;

namespace Fcpyd.Application.Tests.Auth;

/// <summary>
/// Pruebas unitarias de FCPYD-2: motor OTP (UPSERT, cooldown, 3/hora, expiración 2 min, uso único, 5 intentos),
/// primer ingreso condicional y recuperación de contraseña con auditoría.
/// </summary>
public sealed class OtpAndPasswordUseCasesTests
{
    private readonly Mock<IOtpRepository> _otpRepo = new();
    private readonly Mock<IUserRepository> _userRepo = new();
    private readonly Mock<IRefreshTokenRepository> _refreshRepo = new();
    private readonly Mock<IPasswordResetAuditRepository> _auditRepo = new();
    private readonly Mock<IUnitOfWork> _uow = new();
    private readonly Mock<IPiiEncryptionService> _pii = new();
    private readonly Mock<IBlindIndexService> _blindIndex = new();
    private readonly Mock<ITokenHashService> _tokenHash = new();
    private readonly Mock<IPasswordHasher> _passwordHasher = new();
    private readonly Mock<IJwtTokenGenerator> _jwtGenerator = new();
    private readonly Mock<IEmailService> _emailService = new();
    private readonly Mock<ICurrentUserService> _currentUser = new();
    private readonly Mock<IDateTimeProvider> _clock = new();
    private DateTime _now = new(2026, 6, 15, 14, 0, 0, DateTimeKind.Utc);

    public OtpAndPasswordUseCasesTests()
    {
        _clock.Setup(c => c.UtcNow).Returns(() => _now);
        _pii.Setup(p => p.Encrypt(It.IsAny<string>())).Returns<string>(s => $"enc:{s}");
        _pii.Setup(p => p.Decrypt(It.IsAny<string>())).Returns<string>(s => s.Replace("enc:", string.Empty));
        _tokenHash.Setup(t => t.ComputeSha256Hex(It.IsAny<string>())).Returns<string>(s => $"sha:{s}");
        _tokenHash.Setup(t => t.FixedTimeEqualsHex(It.IsAny<string>(), It.IsAny<string>())).Returns<string, string>((a, b) => a == b);
        _uow.Setup(u => u.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task>>(), It.IsAny<CancellationToken>()))
            .Returns<Func<CancellationToken, Task>, CancellationToken>((fn, ct) => fn(ct));
        _uow.Setup(u => u.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task<CompleteFirstLoginResponse>>>(), It.IsAny<CancellationToken>()))
            .Returns<Func<CancellationToken, Task<CompleteFirstLoginResponse>>, CancellationToken>((fn, ct) => fn(ct));
    }

    [Fact]
    public async Task OtpService_ShouldEnforceCooldownAndHourlyLimitWithSingleRowUpsert()
    {
        var userId = Guid.NewGuid();
        OtpVerificationCode? stored = null;
        _otpRepo.Setup(r => r.GetByUserAndPurposeAsync(userId, OtpPurpose.VERIFICAR_EMAIL, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => stored);
        _otpRepo.Setup(r => r.UpsertAsync(It.IsAny<OtpVerificationCode>(), It.IsAny<CancellationToken>()))
            .Callback<OtpVerificationCode, CancellationToken>((o, _) => stored = o)
            .Returns(Task.CompletedTask);

        var service = new OtpService(_otpRepo.Object, _uow.Object, _pii.Object, _tokenHash.Object, _clock.Object);

        // 1er envío OK
        var code1 = await service.GenerateAndStoreOtpAsync(userId, OtpPurpose.VERIFICAR_EMAIL, "socio@uajms.edu.bo");
        Assert.Equal(6, code1.Length);

        // Antes de 2 min -> cooldown activo
        _now = _now.AddMinutes(1);
        var coolEx = await Assert.ThrowsAsync<DomainException>(() =>
            service.GenerateAndStoreOtpAsync(userId, OtpPurpose.VERIFICAR_EMAIL, "socio@uajms.edu.bo"));
        Assert.Equal(ErrorCatalog.Auth.OtpCooldownActive, coolEx.Error);

        // 2do y 3er envío tras 2 min cada uno -> OK (UPSERT sobre la misma fila)
        _now = _now.AddMinutes(2);
        await service.GenerateAndStoreOtpAsync(userId, OtpPurpose.VERIFICAR_EMAIL, "socio@uajms.edu.bo");
        _now = _now.AddMinutes(3);
        await service.GenerateAndStoreOtpAsync(userId, OtpPurpose.VERIFICAR_EMAIL, "socio@uajms.edu.bo");

        // 4to envío dentro de la misma hora -> límite horario excedido
        _now = _now.AddMinutes(3);
        var limitEx = await Assert.ThrowsAsync<DomainException>(() =>
            service.GenerateAndStoreOtpAsync(userId, OtpPurpose.VERIFICAR_EMAIL, "socio@uajms.edu.bo"));
        Assert.Equal(ErrorCatalog.Auth.OtpHourlyLimitExceeded, limitEx.Error);
    }

    [Fact]
    public async Task OtpService_ShouldEnforceExpirationSingleUseAndMaxFiveAttempts()
    {
        var userId = Guid.NewGuid();
        var otp = OtpVerificationCode.Create(userId, OtpPurpose.RESET_PASSWORD, "enc:a@b.com", "sha:123456", _now);
        _otpRepo.Setup(r => r.GetByUserAndPurposeAsync(userId, OtpPurpose.RESET_PASSWORD, It.IsAny<CancellationToken>()))
            .ReturnsAsync(otp);

        var service = new OtpService(_otpRepo.Object, _uow.Object, _pii.Object, _tokenHash.Object, _clock.Object);

        // 4 fallos -> OTP_INVALIDO; 5to fallo -> OTP_MAX_INTENTOS
        for (var i = 0; i < 4; i++)
        {
            var ex = await Assert.ThrowsAsync<DomainException>(() =>
                service.ValidateAndConsumeOtpAsync(userId, OtpPurpose.RESET_PASSWORD, "000000"));
            Assert.Equal(ErrorCatalog.Auth.OtpInvalid, ex.Error);
        }

        var maxEx = await Assert.ThrowsAsync<DomainException>(() =>
            service.ValidateAndConsumeOtpAsync(userId, OtpPurpose.RESET_PASSWORD, "000000"));
        Assert.Equal(ErrorCatalog.Auth.OtpMaxAttempts, maxEx.Error);

        // Nuevo OTP expirado tras > 2 min -> OTP_EXPIRADO
        var expiredOtp = OtpVerificationCode.Create(userId, OtpPurpose.RESET_PASSWORD, "enc:a@b.com", "sha:654321", _now);
        _otpRepo.Setup(r => r.GetByUserAndPurposeAsync(userId, OtpPurpose.RESET_PASSWORD, It.IsAny<CancellationToken>()))
            .ReturnsAsync(expiredOtp);
        _now = _now.AddMinutes(3);

        var expEx = await Assert.ThrowsAsync<DomainException>(() =>
            service.ValidateAndConsumeOtpAsync(userId, OtpPurpose.RESET_PASSWORD, "654321"));
        Assert.Equal(ErrorCatalog.Auth.OtpExpired, expEx.Error);

        // Uso único: consume OK la 1ra vez y rechaza la 2da
        var freshOtp = OtpVerificationCode.Create(userId, OtpPurpose.RESET_PASSWORD, "enc:a@b.com", "sha:999999", _now);
        _otpRepo.Setup(r => r.GetByUserAndPurposeAsync(userId, OtpPurpose.RESET_PASSWORD, It.IsAny<CancellationToken>()))
            .ReturnsAsync(freshOtp);

        await service.ValidateAndConsumeOtpAsync(userId, OtpPurpose.RESET_PASSWORD, "999999");
        Assert.True(freshOtp.Used);

        var reuseEx = await Assert.ThrowsAsync<DomainException>(() =>
            service.ValidateAndConsumeOtpAsync(userId, OtpPurpose.RESET_PASSWORD, "999999"));
        Assert.Equal(ErrorCatalog.Auth.OtpInvalid, reuseEx.Error);
    }

    [Fact]
    public async Task CompleteFirstLogin_ShouldWorkWithAndWithoutVerifiedEmail()
    {
        // Caso A: ya tiene correo verificado -> no pide OTP
        var userVerified = User.Create("encCi", null, "cihash", "enc:ok@uajms.edu.bo", "mailhash", true, "old", true, UserRole.SOCIO, _now);
        _currentUser.Setup(c => c.UserId).Returns(userVerified.Id);
        _userRepo.Setup(r => r.GetByIdAsync(userVerified.Id, It.IsAny<CancellationToken>())).ReturnsAsync(userVerified);
        _passwordHasher.Setup(h => h.Hash("NuevaClave2026!")).Returns("new-bcrypt");
        _jwtGenerator.Setup(j => j.GenerateAccessToken(userVerified)).Returns(("jwt-new", 900));
        _jwtGenerator.Setup(j => j.GenerateRefreshToken(_now)).Returns(("raw-ref", _now.AddDays(7)));

        var otpServiceMock = new Mock<IOtpService>();
        var useCase = new CompleteFirstLoginUseCase(
            _currentUser.Object, _userRepo.Object, _refreshRepo.Object, _uow.Object,
            otpServiceMock.Object, _passwordHasher.Object, _pii.Object, _blindIndex.Object,
            _tokenHash.Object, _jwtGenerator.Object, _clock.Object);

        var resA = await useCase.ExecuteAsync(new CompleteFirstLoginRequest(null, null, "NuevaClave2026!"));
        Assert.Equal("jwt-new", resA.AccessToken);
        Assert.False(userVerified.MustChangePassword);
        otpServiceMock.Verify(o => o.ValidateAndConsumeOtpAsync(It.IsAny<Guid>(), It.IsAny<OtpPurpose>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);

        // Caso B: sin correo verificado -> exige email + otpCode
        var userMigrated = User.Create("encCi", null, "cihash2", null, null, false, "old", true, UserRole.SOCIO, _now);
        _currentUser.Setup(c => c.UserId).Returns(userMigrated.Id);
        _userRepo.Setup(r => r.GetByIdAsync(userMigrated.Id, It.IsAny<CancellationToken>())).ReturnsAsync(userMigrated);
        _blindIndex.Setup(b => b.ComputeHash("migrado@uajms.edu.bo")).Returns("mailhash2");
        _userRepo.Setup(r => r.ExistsByEmailHashAsync("mailhash2", userMigrated.Id, It.IsAny<CancellationToken>())).ReturnsAsync(false);
        _jwtGenerator.Setup(j => j.GenerateAccessToken(userMigrated)).Returns(("jwt-mig", 900));

        var resB = await useCase.ExecuteAsync(new CompleteFirstLoginRequest("migrado@uajms.edu.bo", "482910", "NuevaClave2026!"));
        Assert.Equal("jwt-mig", resB.AccessToken);
        Assert.True(userMigrated.EmailVerified);
        Assert.False(userMigrated.MustChangePassword);
        otpServiceMock.Verify(o => o.ValidateAndConsumeOtpAsync(userMigrated.Id, OtpPurpose.VERIFICAR_EMAIL, "482910", "migrado@uajms.edu.bo", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ConfirmPasswordReset_ShouldRevokeAllRefreshTokensAndCompleteAudit()
    {
        var user = User.Create("encCi", "encComp", "cihash-1D", "enc:s@u.bo", "mh", true, "old", false, UserRole.SOCIO, _now);
        var audit = PasswordResetAudit.Create(user.Id, "enc:s@u.bo", "127.0.0.1", _now);
        var otpServiceMock = new Mock<IOtpService>();

        _blindIndex.Setup(b => b.ComputeHash("1892666|1D")).Returns("cihash-1D");
        _userRepo.Setup(r => r.GetByCiHashAsync("cihash-1D", It.IsAny<CancellationToken>())).ReturnsAsync(user);
        _passwordHasher.Setup(h => h.Hash("ResetClave2026!")).Returns("reset-bcrypt");
        _auditRepo.Setup(r => r.GetLatestPendingByUserIdAsync(user.Id, It.IsAny<CancellationToken>())).ReturnsAsync(audit);

        var useCase = new ConfirmPasswordResetUseCase(
            _userRepo.Object, _refreshRepo.Object, _auditRepo.Object, _uow.Object,
            _blindIndex.Object, otpServiceMock.Object, _passwordHasher.Object, _clock.Object);

        var res = await useCase.ExecuteAsync(new ConfirmPasswordResetRequest("1892666", "1d", "482910", "ResetClave2026!"));

        Assert.False(string.IsNullOrWhiteSpace(res.Message));
        Assert.Equal("reset-bcrypt", user.PasswordHash);
        Assert.True(audit.Completed);
        _refreshRepo.Verify(r => r.RevokeAllByUserIdAsync(user.Id, It.IsAny<CancellationToken>()), Times.Once);
    }
}
