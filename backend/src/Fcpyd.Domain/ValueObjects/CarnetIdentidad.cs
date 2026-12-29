using System.Text.RegularExpressions;
using Fcpyd.Domain.Errors;
using Fcpyd.Domain.Exceptions;

namespace Fcpyd.Domain.ValueObjects;

/// <summary>
/// Value Object para el Carnet de Identidad boliviano con complemento separado.
/// Normaliza el complemento con Trim().ToUpperInvariant() y genera la clave exacta de Blind Index.
/// </summary>
public sealed partial record CarnetIdentidad
{
    /// <summary>Número base de C.I. (5 a 12 dígitos).</summary>
    public string Ci { get; }

    /// <summary>Complemento opcional normalizado en mayúsculas (1 a 3 alfanuméricos o null).</summary>
    public string? Complement { get; }

    private CarnetIdentidad(string ci, string? complement)
    {
        Ci = ci;
        Complement = complement;
    }

    /// <summary>
    /// Crea y valida un CarnetIdentidad normalizado, lanzando DomainException si incumple formato.
    /// </summary>
    public static CarnetIdentidad Create(string? ci, string? complement)
    {
        var errors = new Dictionary<string, string[]>();
        var normalizedCi = ci?.Trim() ?? string.Empty;

        if (string.IsNullOrWhiteSpace(normalizedCi))
        {
            errors["ci"] = ["El C.I. es obligatorio."];
        }
        else if (!CiDigitsRegex().IsMatch(normalizedCi))
        {
            errors["ci"] = ["El C.I. debe contener únicamente entre 5 y 12 dígitos numéricos."];
        }

        string? normalizedComplement = null;
        if (!string.IsNullOrWhiteSpace(complement))
        {
            normalizedComplement = complement.Trim().ToUpperInvariant();
            if (!ComplementRegex().IsMatch(normalizedComplement))
            {
                errors["complement"] = ["El complemento debe contener entre 1 y 3 caracteres alfanuméricos."];
            }
        }

        if (errors.Count > 0)
        {
            throw new DomainException(ErrorCatalog.Common.ValidationFailed, validationErrors: errors);
        }

        return new CarnetIdentidad(normalizedCi, normalizedComplement);
    }

    /// <summary>
    /// Retorna la cadena canónica "{ci}|{complement_upper_or_empty}" usada para calcular ci_hash con HMAC-SHA256.
    /// </summary>
    public string ToBlindIndexInput() => $"{Ci}|{Complement ?? string.Empty}";

    /// <summary>
    /// Formato legible para documentos o vistas (ej. "1892666-1D" o "1892666").
    /// </summary>
    public string ToDisplayString() => string.IsNullOrEmpty(Complement) ? Ci : $"{Ci}-{Complement}";

    [GeneratedRegex(@"^\d{5,12}$", RegexOptions.Compiled)]
    private static partial Regex CiDigitsRegex();

    [GeneratedRegex(@"^[A-Z0-9]{1,3}$", RegexOptions.Compiled)]
    private static partial Regex ComplementRegex();
}
