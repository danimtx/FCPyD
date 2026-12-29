using Fcpyd.Domain.Entities;
using Fcpyd.Domain.Enums;
using Fcpyd.Domain.Errors;
using Fcpyd.Domain.Exceptions;
using Fcpyd.Domain.Services;

namespace Fcpyd.Domain.Tests.Services;

/// <summary>
/// Pruebas unitarias de ValidadorReingreso (RejoinValidator): RECOVERY >= 50% vs NEW_AFFILIATION.
/// </summary>
public sealed class RejoinValidatorTests
{
    [Fact]
    public void Validate_Recovery_ShouldSucceed_WhenDepositIsAtLeast50Percent()
    {
        var now = DateTime.UtcNow;
        var aff = Affiliation.CreateNew(Guid.NewGuid(), 1, 2024, 6, 1000.00m, null, now);
        aff.ApplyFinalWithdrawal(now);

        RejoinValidator.Validate([aff], RejoinMode.RECOVERY, 500.00m, 100.00m);
    }

    [Fact]
    public void Validate_Recovery_ShouldThrowInsufficientRejoinAmount_WhenBelow50Percent()
    {
        var now = DateTime.UtcNow;
        var aff = Affiliation.CreateNew(Guid.NewGuid(), 1, 2024, 6, 1000.00m, null, now);
        aff.ApplyFinalWithdrawal(now);

        var ex = Assert.Throws<DomainException>(() =>
            RejoinValidator.Validate([aff], RejoinMode.RECOVERY, 499.99m, 100.00m));

        Assert.Equal(ErrorCatalog.Members.InsufficientRejoinAmount, ex.Error);
    }

    [Fact]
    public void Validate_Recovery_ShouldThrowAffiliationNotRecoverable_WhenClosedPermanently()
    {
        var now = DateTime.UtcNow;
        var aff = Affiliation.CreateNew(Guid.NewGuid(), 1, 2024, 6, 1000.00m, null, now);
        aff.ApplyFinalWithdrawal(now);
        aff.ClosePermanently();

        var ex = Assert.Throws<DomainException>(() =>
            RejoinValidator.Validate([aff], RejoinMode.RECOVERY, 600.00m, 100.00m));

        Assert.Equal(ErrorCatalog.Members.AffiliationNotRecoverable, ex.Error);
    }

    [Fact]
    public void Validate_ShouldThrowAlreadyActive_WhenActiveAffiliationExists()
    {
        var aff = Affiliation.CreateNew(Guid.NewGuid(), 1, 2024, 6, 150.00m, null, DateTime.UtcNow);

        var ex = Assert.Throws<DomainException>(() =>
            RejoinValidator.Validate([aff], RejoinMode.NEW_AFFILIATION, 150.00m, 100.00m));

        Assert.Equal(ErrorCatalog.Members.AlreadyActive, ex.Error);
    }
}
