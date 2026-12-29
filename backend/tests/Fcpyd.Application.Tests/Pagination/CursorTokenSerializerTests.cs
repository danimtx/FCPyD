using Fcpyd.Application.Common.Pagination;
using Fcpyd.Domain.Errors;
using Fcpyd.Domain.Exceptions;

namespace Fcpyd.Application.Tests.Pagination;

/// <summary>
/// Pruebas unitarias del serializador de cursor Base64URL con discriminador de endpoint.
/// </summary>
public sealed class CursorTokenSerializerTests
{
    private sealed record SampleCursor(long LastId);

    [Fact]
    public void EncodeAndDecode_ShouldRoundTrip_WhenKindMatches()
    {
        var token = CursorTokenSerializer.Encode("kardex", new SampleCursor(1054));
        var decoded = CursorTokenSerializer.Decode<SampleCursor>(token, "kardex");

        Assert.Equal(1054, decoded.LastId);
    }

    [Fact]
    public void Decode_ShouldThrowValidationFailed_WhenKindDoesNotMatch()
    {
        var token = CursorTokenSerializer.Encode("kardex", new SampleCursor(1054));

        var ex = Assert.Throws<DomainException>(() =>
            CursorTokenSerializer.Decode<SampleCursor>(token, "members"));

        Assert.Equal(ErrorCatalog.Common.ValidationFailed, ex.Error);
    }

    [Theory]
    [InlineData("!!!invalid-base64!!!")]
    [InlineData("e30")]
    [InlineData("a")]
    public void Decode_ShouldThrowValidationFailed_WhenTokenIsCorrupted(string badToken)
    {
        var ex = Assert.Throws<DomainException>(() =>
            CursorTokenSerializer.Decode<SampleCursor>(badToken, "members"));

        Assert.Equal(ErrorCatalog.Common.ValidationFailed, ex.Error);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(101)]
    public void ValidatePageSize_ShouldThrowValidationFailed_WhenOutOfRange(int invalidSize)
    {
        var ex = Assert.Throws<DomainException>(() =>
            CursorTokenSerializer.ValidatePageSize(invalidSize, 25, 100));

        Assert.Equal(ErrorCatalog.Common.ValidationFailed, ex.Error);
    }
}
