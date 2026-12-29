using Fcpyd.Domain.Errors;
using Fcpyd.Domain.Exceptions;
using Fcpyd.Domain.ValueObjects;

namespace Fcpyd.Domain.Tests.ValueObjects;

/// <summary>
/// Pruebas unitarias de los Value Objects CarnetIdentidad y Money.
/// </summary>
public sealed class ValueObjectsTests
{
    [Fact]
    public void CarnetIdentidad_ShouldNormalizeComplementToUpperInvariant()
    {
        var ci = CarnetIdentidad.Create(" 1892666 ", " 1d ");

        Assert.Equal("1892666", ci.Ci);
        Assert.Equal("1D", ci.Complement);
        Assert.Equal("1892666|1D", ci.ToBlindIndexInput());
    }

    [Fact]
    public void CarnetIdentidad_ShouldProduceDistinctBlindIndexInputs_WithAndWithoutComplement()
    {
        var withoutComplement = CarnetIdentidad.Create("1892666", null);
        var withComplement = CarnetIdentidad.Create("1892666", "1D");

        Assert.Equal("1892666|", withoutComplement.ToBlindIndexInput());
        Assert.Equal("1892666|1D", withComplement.ToBlindIndexInput());
        Assert.NotEqual(withoutComplement.ToBlindIndexInput(), withComplement.ToBlindIndexInput());
    }

    [Theory]
    [InlineData("", null)]
    [InlineData("1234", null)]
    [InlineData("1892666A", null)]
    [InlineData("1892666", "1234")]
    [InlineData("1892666", "1-D")]
    public void CarnetIdentidad_ShouldThrowValidationFailed_WhenInvalid(string ci, string? complement)
    {
        var ex = Assert.Throws<DomainException>(() => CarnetIdentidad.Create(ci, complement));
        Assert.Equal(ErrorCatalog.Common.ValidationFailed, ex.Error);
    }

    [Fact]
    public void Money_ShouldRoundAwayFromZeroToTwoDecimals()
    {
        Assert.Equal(10.01m, Money.From(10.005m).Amount);
        Assert.Equal(10.02m, Money.From(10.015m).Amount);
        Assert.Equal(100.00m, Money.Round(99.996m));
    }
}
