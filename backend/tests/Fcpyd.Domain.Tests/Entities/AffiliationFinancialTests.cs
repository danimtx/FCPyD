using Fcpyd.Domain.Entities;
using Fcpyd.Domain.Enums;
using Fcpyd.Domain.Errors;
using Fcpyd.Domain.Exceptions;

namespace Fcpyd.Domain.Tests.Entities;

/// <summary>
/// Pruebas unitarias de dominio para operaciones financieras de Affiliation:
/// progresión de carencia (1..4 aportes), retiro parcial y retiro definitivo.
/// </summary>
public sealed class AffiliationFinancialTests
{
    [Fact]
    public void ApplyManualContribution_ShouldAccumulateGraceAmountOnlyForFirstThreeContributions()
    {
        var aff = Affiliation.CreateNew(Guid.CreateVersion7(), 1, 2026, 6, 150.00m, null, DateTime.UtcNow);
        Assert.Equal(1, aff.GraceContributionsCount);
        Assert.Equal(150.00m, aff.GraceContributionsAmount);

        // 2do aporte -> suma a carencia (150 + 100 = 250)
        aff.ApplyManualContribution(100.00m);
        Assert.Equal(2, aff.GraceContributionsCount);
        Assert.Equal(250.00m, aff.GraceContributionsAmount);

        // 3er aporte -> suma a carencia (250 + 100 = 350)
        aff.ApplyManualContribution(100.00m);
        Assert.Equal(3, aff.GraceContributionsCount);
        Assert.Equal(350.00m, aff.GraceContributionsAmount);

        // 4to aporte -> incrementa conteo pero CONGELA aportes_carencia_monto en 350.00
        aff.ApplyManualContribution(100.00m);
        Assert.Equal(4, aff.GraceContributionsCount);
        Assert.Equal(350.00m, aff.GraceContributionsAmount);
        Assert.Equal(450.00m, aff.CurrentBalance);
    }

    [Fact]
    public void ApplyPartialWithdrawal_ShouldSucceedBelowBalanceAndRejectAtOrAboveBalance()
    {
        var aff = Affiliation.CreateNew(Guid.CreateVersion7(), 1, 2026, 6, 500.00m, null, DateTime.UtcNow);

        var (prev, res) = aff.ApplyPartialWithdrawal(200.00m);
        Assert.Equal(500.00m, prev);
        Assert.Equal(300.00m, res);
        Assert.Equal(AffiliationStatus.ACTIVA, aff.Status);

        var equalEx = Assert.Throws<DomainException>(() => aff.ApplyPartialWithdrawal(300.00m));
        Assert.Equal(ErrorCatalog.Kardex.PartialWithdrawalExceedsBalance, equalEx.Error);

        var overEx = Assert.Throws<DomainException>(() => aff.ApplyPartialWithdrawal(350.00m));
        Assert.Equal(ErrorCatalog.Kardex.PartialWithdrawalExceedsBalance, overEx.Error);
    }

    [Fact]
    public void ApplyFinalWithdrawal_ShouldLiquidate100PercentAndSetRecoverableStatus()
    {
        var now = DateTime.UtcNow;
        var aff = Affiliation.CreateNew(Guid.CreateVersion7(), 1, 2026, 6, 2000.27m, null, now);

        var (liquidated, minRecovery) = aff.ApplyFinalWithdrawal(now);

        Assert.Equal(2000.27m, liquidated);
        Assert.Equal(1000.14m, minRecovery);
        Assert.Equal(0.00m, aff.CurrentBalance);
        Assert.Equal(AffiliationStatus.RETIRADA_RECUPERABLE, aff.Status);
        Assert.Equal(2000.27m, aff.FinalWithdrawalAmount);
    }
}
