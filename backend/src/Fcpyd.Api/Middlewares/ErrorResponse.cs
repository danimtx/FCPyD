namespace Fcpyd.Api.Middlewares;

/// <summary>
/// Contrato JSON estandarizado para todas las respuestas de error de la API.
/// </summary>
public sealed record ErrorResponse(
    int StatusCode,
    string Code,
    string Message,
    IReadOnlyDictionary<string, string[]>? Errors,
    string TraceId);
