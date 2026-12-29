using Fcpyd.Domain.Entities;
using Fcpyd.Domain.Errors;
using Fcpyd.Domain.Exceptions;
using Fcpyd.Domain.ValueObjects;

namespace Fcpyd.Domain.Tests.Entities;

/// <summary>
/// Pruebas unitarias de dominio para ContributionPause (FROM_DATE_INDEFINITE y SPECIFIC_PERIODS).
/// </summary>
public sealed class ContributionPauseTests
{
    [Fact]
    public void FromDateIndefinite_ShouldCoverPeriodsFromStartOnwards()
    {
        var pause = ContributionPause.CreateFromDateIndefinite(
            Guid.CreateVersion7(), 2026, 7, "Licencia sin goce", Guid.CreateVersion7(), DateTime.UtcNow);

        Assert.False(pause.CoversPeriod(2026, 6));
        Assert.True(pause.CoversPeriod(2026, 7));
        Assert.True(pause.CoversPeriod(2026, 12));
        Assert.True(pause.CoversPeriod(2027, 1));

        pause.Cancel(Guid.CreateVersion7(), DateTime.UtcNow);
        Assert.False(pause.IsActive);
        Assert.False(pause.CoversPeriod(2026, 7));
    }

    [Fact]
    public void SpecificPeriods_ShouldCoverOnlySpecifiedPeriodsAndRejectEmptyList()
    {
        var pause = ContributionPause.CreateSpecificPeriods(
            Guid.CreateVersion7(),
            [PausePeriod.Create(2026, 7), PausePeriod.Create(2026, 8)],
            "Licencia 2 meses",
            Guid.CreateVersion7(),
            DateTime.UtcNow);

        Assert.True(pause.CoversPeriod(2026, 7));
        Assert.True(pause.CoversPeriod(2026, 8));
        Assert.False(pause.CoversPeriod(2026, 9));

        var ex = Assert.Throws<DomainException>(() =>
            ContributionPause.CreateSpecificPeriods(Guid.CreateVersion7(), [], "Motivo", Guid.CreateVersion7(), DateTime.UtcNow));
        Assert.Equal(ErrorCatalog.Common.ValidationFailed, ex.Error);
    }
}
