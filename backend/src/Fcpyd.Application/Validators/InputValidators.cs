using System.Net.Mail;
using System.Text.RegularExpressions;
using Fcpyd.Domain.Errors;
using Fcpyd.Domain.Exceptions;

namespace Fcpyd.Application.Validators;

/// <summary>
/// Validadores reutilizables de formato HTTP/DTO que agrupan errores por campo
/// con ErrorCatalog.Common.ValidationFailed (400).
/// </summary>
public static partial class InputValidators
{
    public static string ValidateEmail(string? email, string fieldName = "email")
    {
        var normalized = email?.Trim().ToLowerInvariant() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(normalized) || normalized.Length > 150 || !IsValidEmailFormat(normalized))
        {
            throw new DomainException(
                ErrorCatalog.Common.ValidationFailed,
                validationErrors: new Dictionary<string, string[]>
                {
                    [fieldName] = ["El correo electrónico proporcionado no tiene un formato válido."]
                });
        }

        return normalized;
    }

    public static void ValidateNewPassword(string? password, string fieldName = "newPassword")
    {
        if (string.IsNullOrWhiteSpace(password) || password.Length < 8 || password.Length > 128)
        {
            throw new DomainException(
                ErrorCatalog.Common.ValidationFailed,
                validationErrors: new Dictionary<string, string[]>
                {
                    [fieldName] = ["La contraseña debe tener entre 8 y 128 caracteres."]
                });
        }
    }

    public static string ValidateOtpCode(string? otpCode, string fieldName = "otpCode")
    {
        var normalized = otpCode?.Trim() ?? string.Empty;
        if (!OtpSixDigitsRegex().IsMatch(normalized))
        {
            throw new DomainException(
                ErrorCatalog.Common.ValidationFailed,
                validationErrors: new Dictionary<string, string[]>
                {
                    [fieldName] = ["El código OTP debe contener exactamente 6 dígitos numéricos."]
                });
        }

        return normalized;
    }

    public static string? ValidateOptionalPhone(string? phone, string fieldName = "phone")
    {
        if (string.IsNullOrWhiteSpace(phone))
            return null;

        var normalized = phone.Trim();
        if (!PhoneRegex().IsMatch(normalized))
        {
            throw new DomainException(
                ErrorCatalog.Common.ValidationFailed,
                validationErrors: new Dictionary<string, string[]>
                {
                    [fieldName] = ["El número de teléfono debe tener entre 7 y 15 dígitos válidos."]
                });
        }

        return normalized;
    }

    private static bool IsValidEmailFormat(string email)
    {
        try
        {
            var addr = new MailAddress(email);
            return string.Equals(addr.Address, email, StringComparison.OrdinalIgnoreCase) && email.Contains('.');
        }
        catch
        {
            return false;
        }
    }

    [GeneratedRegex(@"^\d{6}$", RegexOptions.Compiled)]
    private static partial Regex OtpSixDigitsRegex();

    [GeneratedRegex(@"^\+?[0-9\s\-]{7,15}$", RegexOptions.Compiled)]
    private static partial Regex PhoneRegex();
}
