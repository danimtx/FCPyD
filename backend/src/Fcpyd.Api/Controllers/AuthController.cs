using Fcpyd.Application.DTOs.Auth;
using Fcpyd.Application.UseCases.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Fcpyd.Api.Controllers;

/// <summary>
/// Controlador del Módulo 0: autenticación JWT, Refresh Token rotativo, Logout,
/// primer ingreso condicional y recuperación de contraseña con OTP (Brevo).
/// </summary>
[ApiController]
[Route("api/v1/auth")]
public sealed class AuthController : ControllerBase
{
    private readonly LoginUseCase _loginUseCase;
    private readonly RefreshTokenUseCase _refreshTokenUseCase;
    private readonly LogoutUseCase _logoutUseCase;
    private readonly SendFirstLoginOtpUseCase _sendFirstLoginOtpUseCase;
    private readonly CompleteFirstLoginUseCase _completeFirstLoginUseCase;
    private readonly SendPasswordResetOtpUseCase _sendPasswordResetOtpUseCase;
    private readonly ConfirmPasswordResetUseCase _confirmPasswordResetUseCase;

    public AuthController(
        LoginUseCase loginUseCase,
        RefreshTokenUseCase refreshTokenUseCase,
        LogoutUseCase logoutUseCase,
        SendFirstLoginOtpUseCase sendFirstLoginOtpUseCase,
        CompleteFirstLoginUseCase completeFirstLoginUseCase,
        SendPasswordResetOtpUseCase sendPasswordResetOtpUseCase,
        ConfirmPasswordResetUseCase confirmPasswordResetUseCase)
    {
        _loginUseCase = loginUseCase;
        _refreshTokenUseCase = refreshTokenUseCase;
        _logoutUseCase = logoutUseCase;
        _sendFirstLoginOtpUseCase = sendFirstLoginOtpUseCase;
        _completeFirstLoginUseCase = completeFirstLoginUseCase;
        _sendPasswordResetOtpUseCase = sendPasswordResetOtpUseCase;
        _confirmPasswordResetUseCase = confirmPasswordResetUseCase;
    }

    /// <summary>Inicia sesión con C.I., complemento opcional y contraseña.</summary>
    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting("auth-login")]
    public async Task<ActionResult<LoginResponse>> Login(
        [FromBody] LoginRequest request,
        CancellationToken cancellationToken)
        => Ok(await _loginUseCase.ExecuteAsync(request, cancellationToken));

    /// <summary>Renueva el Access Token aplicando rotación atómica del Refresh Token.</summary>
    [HttpPost("refresh")]
    [AllowAnonymous]
    [EnableRateLimiting("auth-refresh")]
    public async Task<ActionResult<RefreshTokenResponse>> Refresh(
        [FromBody] RefreshTokenRequest request,
        CancellationToken cancellationToken)
        => Ok(await _refreshTokenUseCase.ExecuteAsync(request, cancellationToken));

    /// <summary>Cierra la sesión revocando el Refresh Token proporcionado.</summary>
    [HttpPost("logout")]
    [AllowAnonymous]
    public async Task<ActionResult<MessageResponse>> Logout(
        [FromBody] LogoutRequest request,
        CancellationToken cancellationToken)
        => Ok(await _logoutUseCase.ExecuteAsync(request, cancellationToken));

    /// <summary>Envía OTP de verificación de correo en primer ingreso (solo si hasVerifiedEmail == false).</summary>
    [HttpPost("first-login/send-otp")]
    [Authorize]
    public async Task<ActionResult<SendOtpResponse>> SendFirstLoginOtp(
        [FromBody] SendFirstLoginOtpRequest request,
        CancellationToken cancellationToken)
        => Ok(await _sendFirstLoginOtpUseCase.ExecuteAsync(request, cancellationToken));

    /// <summary>Completa el primer ingreso actualizando contraseña y, si aplica, verificando el correo.</summary>
    [HttpPost("first-login/complete")]
    [Authorize]
    public async Task<ActionResult<CompleteFirstLoginResponse>> CompleteFirstLogin(
        [FromBody] CompleteFirstLoginRequest request,
        CancellationToken cancellationToken)
        => Ok(await _completeFirstLoginUseCase.ExecuteAsync(request, cancellationToken));

    /// <summary>Solicita código OTP de recuperación de contraseña (respuesta genérica anti-enumeración).</summary>
    [HttpPost("password-reset/send-otp")]
    [AllowAnonymous]
    [EnableRateLimiting("auth-reset-send")]
    public async Task<ActionResult<SendOtpResponse>> SendPasswordResetOtp(
        [FromBody] SendPasswordResetOtpRequest request,
        CancellationToken cancellationToken)
        => Ok(await _sendPasswordResetOtpUseCase.ExecuteAsync(request, cancellationToken));

    /// <summary>Confirma la recuperación de contraseña validando el código OTP.</summary>
    [HttpPost("password-reset/confirm")]
    [AllowAnonymous]
    [EnableRateLimiting("auth-reset-confirm")]
    public async Task<ActionResult<MessageResponse>> ConfirmPasswordReset(
        [FromBody] ConfirmPasswordResetRequest request,
        CancellationToken cancellationToken)
        => Ok(await _confirmPasswordResetUseCase.ExecuteAsync(request, cancellationToken));
}
