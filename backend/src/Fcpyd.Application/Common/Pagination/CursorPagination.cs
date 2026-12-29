using System.Text;
using System.Text.Json;
using Fcpyd.Domain.Errors;
using Fcpyd.Domain.Exceptions;

namespace Fcpyd.Application.Common.Pagination;

/// <summary>
/// Respuesta paginada estándar basada en token/cursor opaco Base64URL.
/// </summary>
public sealed record CursorPagedResponse<T>(
    IReadOnlyList<T> Items,
    int PageSize,
    string? NextPageToken,
    bool HasMore);

/// <summary>
/// Serializador de cursores opacos en Base64URL con discriminador de tipo (kind)
/// para evitar reutilización cruzada entre endpoints distintos.
/// </summary>
public static class CursorTokenSerializer
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private sealed record CursorEnvelope<TPayload>(string Kind, TPayload Payload);

    /// <summary>Codifica un cursor en Base64URL sin padding.</summary>
    public static string Encode<TPayload>(string kind, TPayload payload)
    {
        var envelope = new CursorEnvelope<TPayload>(kind, payload);
        var json = JsonSerializer.Serialize(envelope, JsonOptions);
        var bytes = Encoding.UTF8.GetBytes(json);
        return Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }

    /// <summary>
    /// Decodifica y valida un token de paginación. Lanza DomainException (400 VALIDACION_FALLIDA)
    /// si el token está corrupto o pertenece a otro endpoint.
    /// </summary>
    public static TPayload Decode<TPayload>(string pageToken, string expectedKind)
    {
        try
        {
            var base64 = pageToken
                .Replace('-', '+')
                .Replace('_', '/');

            switch (base64.Length % 4)
            {
                case 2: base64 += "=="; break;
                case 3: base64 += "="; break;
                case 1: throw new FormatException("Longitud Base64URL inválida.");
            }

            var bytes = Convert.FromBase64String(base64);
            var json = Encoding.UTF8.GetString(bytes);
            var envelope = JsonSerializer.Deserialize<CursorEnvelope<TPayload>>(json, JsonOptions);

            if (envelope is null ||
                !string.Equals(envelope.Kind, expectedKind, StringComparison.Ordinal) ||
                envelope.Payload is null)
            {
                throw InvalidTokenException();
            }

            return envelope.Payload;
        }
        catch (DomainException)
        {
            throw;
        }
        catch
        {
            throw InvalidTokenException();
        }
    }

    /// <summary>Valida el rango de pageSize (1..maxPageSize) devolviendo 400 VALIDACION_FALLIDA si incumple.</summary>
    public static int ValidatePageSize(int? requestedPageSize, int defaultPageSize, int maxPageSize = 100)
    {
        var size = requestedPageSize ?? defaultPageSize;
        if (size < 1 || size > maxPageSize)
        {
            throw new DomainException(
                ErrorCatalog.Common.ValidationFailed,
                validationErrors: new Dictionary<string, string[]>
                {
                    ["pageSize"] = [$"El parámetro pageSize debe estar entre 1 y {maxPageSize}."]
                });
        }

        return size;
    }

    private static DomainException InvalidTokenException() =>
        new(
            ErrorCatalog.Common.ValidationFailed,
            validationErrors: new Dictionary<string, string[]>
            {
                ["pageToken"] = ["El token de paginación proporcionado no es válido o está corrupto."]
            });
}
