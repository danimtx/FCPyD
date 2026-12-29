using Fcpyd.Application.DTOs.Auth;
using Fcpyd.Application.Ports.Persistence;
using Fcpyd.Application.Ports.Services;
using Fcpyd.Domain.Entities;
using Fcpyd.Domain.Errors;
using Fcpyd.Domain.Exceptions;
using Fcpyd.Domain.ValueObjects;

namespace Fcpyd.Application.UseCases.Auth;

/// <summary>
/// Caso de uso de inicio de sesión con C.I. + complemento normalizado,
/// control de bloqueo temporal (15 min tras 5 fallos) y emisión de JWT + Refresh Token.
/// </summary>
public sealed class LoginUseCase
{
    private readonly IUserRepository _userRepository;
    private readonly IRefreshTokenRepository _refreshTokenRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IBlindIndexService _blindIndexService;
    private readonly ITokenHashService _tokenHashService;
    private readonly IJwtTokenGenerator _jwtTokenGenerator;
    private readonly IDateTimeProvider _dateTimeProvider;

    public LoginUseCase(
        IUserRepository userRepository,
        IRefreshTokenRepository refreshTokenRepository,
        IUnitOfWork unitOfWork,
        IPasswordHasher passwordHasher,
        IBlindIndexService blindIndexService,
        ITokenHashService tokenHashService,
        IJwtTokenGenerator jwtTokenGenerator,
        IDateTimeProvider dateTimeProvider)
    {
        _userRepository = userRepository;
        _refreshTokenRepository = refreshTokenRepository;
        _unitOfWork = unitOfWork;
        _passwordHasher = passwordHasher;
        _blindIndexService = blindIndexService;
        _tokenHashService = tokenHashService;
        _jwtTokenGenerator = jwtTokenGenerator;
        _dateTimeProvider = dateTimeProvider;
    }

    public async Task<LoginResponse> ExecuteAsync(LoginRequest request, CancellationToken cancellationToken = default)
    {
        var identity = CarnetIdentidad.Create(request.Ci, request.Complement);
        if (string.IsNullOrWhiteSpace(request.Password))
        {
            throw new DomainException(
                ErrorCatalog.Common.ValidationFailed,
                validationErrors: new Dictionary<string, string[]>
                {
                    ["password"] = ["La contraseña es obligatoria."]
                });
        }

        var ciHash = _blindIndexService.ComputeHash(identity.ToBlindIndexInput());
        var user = await _userRepository.GetByCiHashAsync(ciHash, cancellationToken);
        if (user is null)
        {
            throw new DomainException(ErrorCatalog.Auth.InvalidCredentials);
        }

        if (!user.IsActive)
        {
            throw new DomainException(ErrorCatalog.Auth.AccountInactive);
        }

        var nowUtc = _dateTimeProvider.UtcNow;
        if (user.IsTemporarilyLocked(nowUtc))
        {
            throw new DomainException(ErrorCatalog.Auth.AccountLocked);
        }

        if (!_passwordHasher.Verify(request.Password, user.PasswordHash))
        {
            user.RegisterFailedLogin(nowUtc);
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            if (user.IsTemporarilyLocked(nowUtc))
            {
                throw new DomainException(ErrorCatalog.Auth.AccountLocked);
            }

            throw new DomainException(ErrorCatalog.Auth.InvalidCredentials);
        }

        user.RegisterSuccessfulLogin(nowUtc);

        var (accessToken, expiresInSeconds) = _jwtTokenGenerator.GenerateAccessToken(user);
        var (rawRefreshToken, refreshExpiresAtUtc) = _jwtTokenGenerator.GenerateRefreshToken(nowUtc);
        var refreshTokenHash = _tokenHashService.ComputeSha256Hex(rawRefreshToken);

        await _refreshTokenRepository.AddAsync(
            RefreshToken.Create(user.Id, refreshTokenHash, refreshExpiresAtUtc, nowUtc),
            cancellationToken);

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return new LoginResponse(
            AccessToken: accessToken,
            ExpiresInSeconds: expiresInSeconds,
            RefreshToken: rawRefreshToken,
            User: new AuthenticatedUserDto(
                Id: user.Id,
                Ci: identity.Ci,
                Complement: identity.Complement,
                Role: user.Role.ToString(),
                MustChangePassword: user.MustChangePassword,
                HasVerifiedEmail: user.EmailVerified));
    }
}

/// <summary>
/// Caso de uso de renovación de sesión con rotación atómica de Refresh Token.
/// </summary>
public sealed class RefreshTokenUseCase
{
    private readonly IUserRepository _userRepository;
    private readonly IRefreshTokenRepository _refreshTokenRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ITokenHashService _tokenHashService;
    private readonly IJwtTokenGenerator _jwtTokenGenerator;
    private readonly IDateTimeProvider _dateTimeProvider;

    public RefreshTokenUseCase(
        IUserRepository userRepository,
        IRefreshTokenRepository refreshTokenRepository,
        IUnitOfWork unitOfWork,
        ITokenHashService tokenHashService,
        IJwtTokenGenerator jwtTokenGenerator,
        IDateTimeProvider dateTimeProvider)
    {
        _userRepository = userRepository;
        _refreshTokenRepository = refreshTokenRepository;
        _unitOfWork = unitOfWork;
        _tokenHashService = tokenHashService;
        _jwtTokenGenerator = jwtTokenGenerator;
        _dateTimeProvider = dateTimeProvider;
    }

    public async Task<RefreshTokenResponse> ExecuteAsync(RefreshTokenRequest request, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            throw new DomainException(
                ErrorCatalog.Common.ValidationFailed,
                validationErrors: new Dictionary<string, string[]>
                {
                    ["refreshToken"] = ["El refreshToken es obligatorio."]
                });
        }

        var nowUtc = _dateTimeProvider.UtcNow;
        var incomingHash = _tokenHashService.ComputeSha256Hex(request.RefreshToken.Trim());
        var storedToken = await _refreshTokenRepository.GetByTokenHashAsync(incomingHash, cancellationToken);

        if (storedToken is null ||
            !_tokenHashService.FixedTimeEqualsHex(incomingHash, storedToken.TokenHash) ||
            !storedToken.IsValid(nowUtc))
        {
            throw new DomainException(ErrorCatalog.Auth.InvalidRefreshToken);
        }

        var user = await _userRepository.GetByIdAsync(storedToken.UserId, cancellationToken);
        if (user is null)
        {
            throw new DomainException(ErrorCatalog.Auth.InvalidRefreshToken);
        }

        if (!user.IsActive)
        {
            throw new DomainException(ErrorCatalog.Auth.AccountInactive);
        }

        return await _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var revoked = await _refreshTokenRepository.TryRevokeAtomicallyAsync(storedToken.Id, ct);
            if (!revoked)
            {
                throw new DomainException(ErrorCatalog.Auth.InvalidRefreshToken);
            }

            var (accessToken, expiresInSeconds) = _jwtTokenGenerator.GenerateAccessToken(user);
            var (newRawRefresh, newExpiresAtUtc) = _jwtTokenGenerator.GenerateRefreshToken(nowUtc);
            var newHash = _tokenHashService.ComputeSha256Hex(newRawRefresh);

            await _refreshTokenRepository.AddAsync(
                RefreshToken.Create(user.Id, newHash, newExpiresAtUtc, nowUtc),
                ct);

            await _unitOfWork.SaveChangesAsync(ct);

            return new RefreshTokenResponse(accessToken, expiresInSeconds, newRawRefresh);
        }, cancellationToken);
    }
}

/// <summary>
/// Caso de uso de cierre de sesión revocando el Refresh Token en base de datos.
/// </summary>
public sealed class LogoutUseCase
{
    private readonly IRefreshTokenRepository _refreshTokenRepository;
    private readonly ITokenHashService _tokenHashService;

    public LogoutUseCase(
        IRefreshTokenRepository refreshTokenRepository,
        ITokenHashService tokenHashService)
    {
        _refreshTokenRepository = refreshTokenRepository;
        _tokenHashService = tokenHashService;
    }

    public async Task<MessageResponse> ExecuteAsync(LogoutRequest request, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            throw new DomainException(
                ErrorCatalog.Common.ValidationFailed,
                validationErrors: new Dictionary<string, string[]>
                {
                    ["refreshToken"] = ["El refreshToken es obligatorio."]
                });
        }

        var hash = _tokenHashService.ComputeSha256Hex(request.RefreshToken.Trim());
        var stored = await _refreshTokenRepository.GetByTokenHashAsync(hash, cancellationToken);
        if (stored is not null && _tokenHashService.FixedTimeEqualsHex(hash, stored.TokenHash))
        {
            await _refreshTokenRepository.TryRevokeAtomicallyAsync(stored.Id, cancellationToken);
        }

        return new MessageResponse("Sesión cerrada correctamente.");
    }
}
