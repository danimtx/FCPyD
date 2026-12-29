namespace Fcpyd.Application.DTOs.Auth;

public sealed record SendFirstLoginOtpRequest(string Email);

public sealed record SendOtpResponse(string Message, int ExpiresInSeconds);

public sealed record CompleteFirstLoginRequest(
    string? Email,
    string? OtpCode,
    string NewPassword);

public sealed record CompleteFirstLoginResponse(
    string Message,
    string AccessToken,
    int ExpiresInSeconds,
    string RefreshToken);

public sealed record SendPasswordResetOtpRequest(
    string Ci,
    string? Complement,
    string Email);

public sealed record ConfirmPasswordResetRequest(
    string Ci,
    string? Complement,
    string OtpCode,
    string NewPassword);
