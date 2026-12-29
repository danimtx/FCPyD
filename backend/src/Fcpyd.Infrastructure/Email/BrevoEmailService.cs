using System.Net.Http.Json;
using Fcpyd.Application.Ports.Services;
using Fcpyd.Domain.Enums;
using Fcpyd.Domain.Errors;
using Fcpyd.Domain.Exceptions;
using Fcpyd.Infrastructure.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Fcpyd.Infrastructure.Email;

/// <summary>
/// Adaptador de envío de correos OTP mediante la API transaccional v3 de Brevo.
/// Nunca registra correos ni códigos OTP en los logs.
/// </summary>
public sealed class BrevoEmailService : IEmailService
{
    private readonly HttpClient _httpClient;
    private readonly BrevoOptions _options;
    private readonly ILogger<BrevoEmailService> _logger;

    public BrevoEmailService(
        HttpClient httpClient,
        IOptions<BrevoOptions> options,
        ILogger<BrevoEmailService> logger)
    {
        _httpClient = httpClient;
        _options = options.Value;
        _logger = logger;
    }

    public async Task SendOtpEmailAsync(
        string destinationEmail,
        string otpCode,
        OtpPurpose purpose,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_options.ApiKey) || string.IsNullOrWhiteSpace(_options.SenderEmail))
        {
            _logger.LogError("Configuración de Brevo incompleta al intentar enviar correo OTP.");
            throw new DomainException(ErrorCatalog.Common.InternalError);
        }

        var subject = purpose == OtpPurpose.VERIFICAR_EMAIL
            ? "FCPyD — Código de verificación de correo"
            : "FCPyD — Código de recuperación de contraseña";

        var htmlContent = purpose == OtpPurpose.VERIFICAR_EMAIL
            ? $"<p>Tu código de verificación para completar tu primer ingreso al FCPyD es: <strong>{otpCode}</strong>.</p><p>Este código vence en 2 minutos.</p>"
            : $"<p>Tu código para restablecer tu contraseña en el sistema FCPyD es: <strong>{otpCode}</strong>.</p><p>Este código vence en 2 minutos. Si no solicitaste este cambio, ignora este mensaje.</p>";

        using var request = new HttpRequestMessage(HttpMethod.Post, "smtp/email");
        request.Headers.Add("api-key", _options.ApiKey);
        request.Content = JsonContent.Create(new
        {
            sender = new { name = _options.SenderName, email = _options.SenderEmail },
            to = new[] { new { email = destinationEmail } },
            subject,
            htmlContent
        });

        using var response = await _httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            _logger.LogError("Brevo devolvió HTTP {StatusCode} al enviar correo OTP ({Purpose}).", (int)response.StatusCode, purpose);
            throw new DomainException(
                ErrorCatalog.Common.InternalError,
                "No se pudo enviar el código de verificación por correo en este momento. Intenta nuevamente.");
        }
    }
}
