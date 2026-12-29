using Fcpyd.Application.DTOs.Auth;
using Fcpyd.Application.Ports.Persistence;
using Fcpyd.Application.Ports.Services;
using Fcpyd.Application.UseCases.Auth;
using Fcpyd.Domain.Entities;
using Fcpyd.Domain.Enums;
using Fcpyd.Domain.Errors;
using Fcpyd.Domain.Exceptions;
using Moq;

namespace Fcpyd.Application.Tests.Auth;

/// <summary>
/// Pruebas unitarias de FCPYD-1: Login con C.I.+complemento, lockout 5 fallos, rotación Refresh Token y Logout.
/// </summary>
public sealed class AuthUseCasesTests
{
    private readonly Mock<IUserRepository> _userRepo = new();
    private readonly Mock<IRefreshTokenRepository> _refreshRepo = new();
    private readonly Mock<IUnitOfWork> _uow = new();
    private readonly Mock<IPasswordHasher> _passwordHasher = new();
    private readonly Mock<IBlindIndexService> _blindIndex = new();
    private readonly Mock<ITokenHashService> _tokenHash = new();
    private readonly Mock<IJwtTokenGenerator> _jwtGenerator = new();
    private readonly Mock<IDateTimeProvider> _clock = new();
    private readonly DateTime _now = new(2026, 6, 15, 14, 0, 0, DateTimeKind.Utc);

    public AuthUseCasesTests()
    {
        _clock.Setup(c => c.UtcNow).Returns(_now);
        _uow.Setup(u => u.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task<RefreshTokenResponse>>>(), It.IsAny<CancellationToken>()))
            .Returns<Func<CancellationToken, Task<RefreshTokenResponse>>, CancellationToken>((fn, ct) => fn(ct));
    }

    [Fact]
    public async Task Login_ShouldNormalizeComplementAndReturnTokens()
    {
        var user = User.Create("encCi", "encComp", "cihash-1D", "encMail", "mailhash", true, "bcrypt", false, UserRole.SOCIO, _now);

        _blindIndex.Setup(b => b.ComputeHash("1892666|1D")).Returns("cihash-1D");
        _userRepo.Setup(r => r.GetByCiHashAsync("cihash-1D", It.IsAny<CancellationToken>())).ReturnsAsync(user);
        _passwordHasher.Setup(h => h.Verify("Pass123!", "bcrypt")).Returns(true);
        _jwtGenerator.Setup(j => j.GenerateAccessToken(user)).Returns(("jwt-token", 900));
        _jwtGenerator.Setup(j => j.GenerateRefreshToken(_now)).Returns(("raw-refresh", _now.AddDays(7)));
        _tokenHash.Setup(t => t.ComputeSha256Hex("raw-refresh")).Returns("hashed-refresh");

        var useCase = new LoginUseCase(_userRepo.Object, _refreshRepo.Object, _uow.Object, _passwordHasher.Object, _blindIndex.Object, _tokenHash.Object, _jwtGenerator.Object, _clock.Object);

        var response = await useCase.ExecuteAsync(new LoginRequest("1892666", "1d", "Pass123!"));

        Assert.Equal("jwt-token", response.AccessToken);
        Assert.Equal("raw-refresh", response.RefreshToken);
        Assert.Equal("1D", response.User.Complement);
        Assert.Equal(user.Id, response.User.Id);
        _refreshRepo.Verify(r => r.AddAsync(It.Is<RefreshToken>(rt => rt.TokenHash == "hashed-refresh"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Login_ShouldLockAccountAfterFiveFailedAttempts()
    {
        var user = User.Create("encCi", null, "cihash", null, null, false, "bcrypt", true, UserRole.SOCIO, _now);
        _blindIndex.Setup(b => b.ComputeHash("1892666|")).Returns("cihash");
        _userRepo.Setup(r => r.GetByCiHashAsync("cihash", It.IsAny<CancellationToken>())).ReturnsAsync(user);
        _passwordHasher.Setup(h => h.Verify(It.IsAny<string>(), "bcrypt")).Returns(false);

        var useCase = new LoginUseCase(_userRepo.Object, _refreshRepo.Object, _uow.Object, _passwordHasher.Object, _blindIndex.Object, _tokenHash.Object, _jwtGenerator.Object, _clock.Object);

        for (var i = 0; i < 4; i++)
        {
            var ex = await Assert.ThrowsAsync<DomainException>(() => useCase.ExecuteAsync(new LoginRequest("1892666", null, "wrong")));
            Assert.Equal(ErrorCatalog.Auth.InvalidCredentials, ex.Error);
        }

        var lockedEx = await Assert.ThrowsAsync<DomainException>(() => useCase.ExecuteAsync(new LoginRequest("1892666", null, "wrong")));
        Assert.Equal(ErrorCatalog.Auth.AccountLocked, lockedEx.Error);
        Assert.True(user.IsTemporarilyLocked(_now));
    }

    [Fact]
    public async Task Refresh_ShouldRotateTokenAndRejectInactiveAccount()
    {
        var user = User.Create("encCi", null, "cihash", null, null, true, "bcrypt", false, UserRole.SOCIO, _now);
        var stored = RefreshToken.Create(user.Id, "old-hash", _now.AddDays(5), _now);

        _tokenHash.Setup(t => t.ComputeSha256Hex("old-raw")).Returns("old-hash");
        _tokenHash.Setup(t => t.FixedTimeEqualsHex("old-hash", "old-hash")).Returns(true);
        _tokenHash.Setup(t => t.ComputeSha256Hex("new-raw")).Returns("new-hash");
        _refreshRepo.Setup(r => r.GetByTokenHashAsync("old-hash", It.IsAny<CancellationToken>())).ReturnsAsync(stored);
        _refreshRepo.Setup(r => r.TryRevokeAtomicallyAsync(stored.Id, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _userRepo.Setup(r => r.GetByIdAsync(user.Id, It.IsAny<CancellationToken>())).ReturnsAsync(user);
        _jwtGenerator.Setup(j => j.GenerateAccessToken(user)).Returns(("new-jwt", 900));
        _jwtGenerator.Setup(j => j.GenerateRefreshToken(_now)).Returns(("new-raw", _now.AddDays(7)));

        var useCase = new RefreshTokenUseCase(_userRepo.Object, _refreshRepo.Object, _uow.Object, _tokenHash.Object, _jwtGenerator.Object, _clock.Object);

        var res = await useCase.ExecuteAsync(new RefreshTokenRequest("old-raw"));
        Assert.Equal("new-jwt", res.AccessToken);
        Assert.Equal("new-raw", res.RefreshToken);

        // Si el usuario es desactivado debe rechazar con 403 CUENTA_INACTIVA
        user.Deactivate(_now);
        var inactiveEx = await Assert.ThrowsAsync<DomainException>(() => useCase.ExecuteAsync(new RefreshTokenRequest("old-raw")));
        Assert.Equal(ErrorCatalog.Auth.AccountInactive, inactiveEx.Error);
    }

    [Fact]
    public async Task Logout_ShouldRevokeRefreshTokenAndReturnOk()
    {
        var stored = RefreshToken.Create(Guid.NewGuid(), "tok-hash", _now.AddDays(5), _now);
        _tokenHash.Setup(t => t.ComputeSha256Hex("tok-raw")).Returns("tok-hash");
        _tokenHash.Setup(t => t.FixedTimeEqualsHex("tok-hash", "tok-hash")).Returns(true);
        _refreshRepo.Setup(r => r.GetByTokenHashAsync("tok-hash", It.IsAny<CancellationToken>())).ReturnsAsync(stored);

        var useCase = new LogoutUseCase(_refreshRepo.Object, _tokenHash.Object);
        var res = await useCase.ExecuteAsync(new LogoutRequest("tok-raw"));

        Assert.False(string.IsNullOrWhiteSpace(res.Message));
        _refreshRepo.Verify(r => r.TryRevokeAtomicallyAsync(stored.Id, It.IsAny<CancellationToken>()), Times.Once);
    }
}
