using System.Text.Json;
using Fcpyd.Domain.Errors;
using Fcpyd.Domain.Exceptions;

namespace Fcpyd.Api.Middlewares;

/// <summary>
/// Middleware global encargado de interceptar cualquier excepción y devolver
/// siempre el formato JSON estandarizado definido en ErrorResponse.
/// </summary>
public sealed class ExceptionHandlingMiddleware
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionHandlingMiddleware> _logger;

    public ExceptionHandlingMiddleware(
        RequestDelegate next,
        ILogger<ExceptionHandlingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (DomainException ex)
        {
            // Error de negocio o validación esperado: devolvemos el código y mensaje en español
            await WriteErrorAsync(
                context,
                ex.Error.StatusCode,
                ex.Error.Code,
                ex.Message,
                ex.ValidationErrors);
        }
        catch (Exception ex)
        {
            // Error no controlado: registramos internamente y nunca filtramos detalles al cliente
            _logger.LogError(ex, "Error interno no controlado. TraceId: {TraceId}", context.TraceIdentifier);

            var internalError = ErrorCatalog.Common.InternalError;
            await WriteErrorAsync(
                context,
                internalError.StatusCode,
                internalError.Code,
                internalError.DefaultMessage,
                errors: null);
        }
    }

    private static Task WriteErrorAsync(
        HttpContext context,
        int statusCode,
        string code,
        string message,
        IReadOnlyDictionary<string, string[]>? errors)
    {
        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/json; charset=utf-8";

        var response = new ErrorResponse(
            StatusCode: statusCode,
            Code: code,
            Message: message,
            Errors: errors,
            TraceId: context.TraceIdentifier);

        return context.Response.WriteAsync(JsonSerializer.Serialize(response, JsonOptions));
    }
}
