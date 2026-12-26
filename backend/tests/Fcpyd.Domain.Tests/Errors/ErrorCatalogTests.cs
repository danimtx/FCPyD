using System.Reflection;
using Fcpyd.Domain.Errors;
using Fcpyd.Domain.Exceptions;

namespace Fcpyd.Domain.Tests.Errors;

/// <summary>
/// Pruebas unitarias de integridad del catálogo centralizado de errores.
/// Garantiza que ningún desarrollador introduzca códigos duplicados o mensajes vacíos.
/// </summary>
public sealed class ErrorCatalogTests
{
    private static IReadOnlyList<ErrorDefinition> GetAllCatalogErrors()
    {
        return typeof(ErrorCatalog)
            .GetNestedTypes(BindingFlags.Public | BindingFlags.Static)
            .SelectMany(t => t.GetFields(BindingFlags.Public | BindingFlags.Static))
            .Where(f => f.FieldType == typeof(ErrorDefinition))
            .Select(f => (ErrorDefinition)f.GetValue(null)!)
            .ToList();
    }

    [Fact]
    public void AllErrors_ShouldHaveUniqueCodes()
    {
        var errors = GetAllCatalogErrors();
        var duplicateCodes = errors
            .GroupBy(e => e.Code, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .ToList();

        Assert.NotEmpty(errors);
        Assert.Empty(duplicateCodes);
    }

    [Fact]
    public void AllErrors_ShouldHaveValidHttpStatusCodesAndNonEmptySpanishMessages()
    {
        var errors = GetAllCatalogErrors();

        foreach (var error in errors)
        {
            Assert.InRange(error.StatusCode, 400, 599);
            Assert.False(string.IsNullOrWhiteSpace(error.Code));
            Assert.Equal(error.Code.ToUpperInvariant(), error.Code);
            Assert.False(string.IsNullOrWhiteSpace(error.DefaultMessage));
        }
    }

    [Fact]
    public void DomainException_ShouldUseDefaultMessage_WhenCustomMessageIsNotProvided()
    {
        var ex = new DomainException(ErrorCatalog.Members.DuplicateCi);

        Assert.Equal(ErrorCatalog.Members.DuplicateCi, ex.Error);
        Assert.Equal(ErrorCatalog.Members.DuplicateCi.DefaultMessage, ex.Message);
        Assert.Null(ex.ValidationErrors);
    }

    [Fact]
    public void DomainException_ShouldUseCustomMessageAndValidationErrors_WhenProvided()
    {
        var validationErrors = new Dictionary<string, string[]>
        {
            ["monthlyFee"] = ["La cuota mensual mínima permitida es Bs. 100.00."]
        };

        var ex = new DomainException(
            ErrorCatalog.Common.ValidationFailed,
            customMessage: "Datos de alta inválidos.",
            validationErrors: validationErrors);

        Assert.Equal(400, ex.Error.StatusCode);
        Assert.Equal("VALIDACION_FALLIDA", ex.Error.Code);
        Assert.Equal("Datos de alta inválidos.", ex.Message);
        Assert.NotNull(ex.ValidationErrors);
        Assert.Single(ex.ValidationErrors);
    }
}
