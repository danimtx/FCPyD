using Fcpyd.Domain.Errors;
using Fcpyd.Domain.Exceptions;

namespace Fcpyd.Api.Middlewares;

/// <summary>
/// Middleware de seguridad que impide a usuarios con mustChangePassword == true
/// acceder a endpoints protegidos fuera del flujo obligatorio de primer ingreso.
/// </summary>
public sealed class MustChangePasswordMiddleware
{
    private static readonly string[] AllowedPathsWhenPasswordChangeRequired =
    [
        "/api/v1/auth/first-login/send-otp",
        "/api/v1/auth/first-login/complete",
        "/api/v1/auth/refresh",
        "/api/v1/auth/logout"
    ];

    private readonly RequestDelegate _next;

    public MustChangePasswordMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (context.User.Identity?.IsAuthenticated == true)
        {
            var mustChange = string.Equals(
                context.User.FindFirst("mustChangePassword")?.Value,
                "true",
                StringComparison.OrdinalIgnoreCase);

            var path = context.Request.Path.Value ?? string.Empty;

            if (mustChange && !IsAllowedPath(path))
            {
                throw new DomainException(
                    ErrorCatalog.Common.Forbidden,
                    "Debes completar tu primer ingreso y cambiar tu contraseña antes de acceder a este recurso.");
            }
        }

        await _next(context);
    }

    private static bool IsAllowedPath(string path) =>
        AllowedPathsWhenPasswordChangeRequired.Any(p =>
            path.Equals(p, StringComparison.OrdinalIgnoreCase));
}
