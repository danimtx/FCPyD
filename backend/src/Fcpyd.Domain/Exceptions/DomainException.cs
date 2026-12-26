using Fcpyd.Domain.Errors;

namespace Fcpyd.Domain.Exceptions;

/// <summary>
/// Excepción única de dominio capturada globalmente por ExceptionHandlingMiddleware
/// para responder siempre con el formato JSON estandarizado del sistema.
/// </summary>
public sealed class DomainException : Exception
{
    /// <summary>Definición del error tomada de ErrorCatalog.</summary>
    public ErrorDefinition Error { get; }

    /// <summary>Errores de validación agrupados por campo (solo cuando aplica).</summary>
    public IReadOnlyDictionary<string, string[]>? ValidationErrors { get; }

    public DomainException(
        ErrorDefinition error,
        string? customMessage = null,
        IReadOnlyDictionary<string, string[]>? validationErrors = null)
        : base(string.IsNullOrWhiteSpace(customMessage) ? error.DefaultMessage : customMessage)
    {
        Error = error ?? throw new ArgumentNullException(nameof(error));
        ValidationErrors = validationErrors;
    }
}
