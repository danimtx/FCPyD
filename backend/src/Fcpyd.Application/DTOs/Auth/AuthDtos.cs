namespace Fcpyd.Application.DTOs.Auth;

public sealed record LoginRequest(string Ci, string? Complement, string Password);

public sealed record AuthenticatedUserDto(
    Guid Id,
    string Ci,
    string? Complement,
    string Role,
    bool MustChangePassword,
    bool HasVerifiedEmail);

public sealed record LoginResponse(
    string AccessToken,
    int ExpiresInSeconds,
    string RefreshToken,
    AuthenticatedUserDto User);

public sealed record RefreshTokenRequest(string RefreshToken);

public sealed record RefreshTokenResponse(
    string AccessToken,
    int ExpiresInSeconds,
    string RefreshToken);

public sealed record LogoutRequest(string RefreshToken);

public sealed record MessageResponse(string Message);
