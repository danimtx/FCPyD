using Fcpyd.Application.DTOs.Kardex;
using Fcpyd.Application.Ports.Persistence;
using Fcpyd.Application.Ports.Services;
using Fcpyd.Application.UseCases.Kardex;
using Fcpyd.Domain.Entities;
using Fcpyd.Domain.Enums;
using Fcpyd.Domain.Errors;
using Fcpyd.Domain.Exceptions;
using Moq;

namespace Fcpyd.Application.Tests.Kardex;

/// <summary>
/// Pruebas unitarias de FCPYD-6 (aporte manual, retiros) y FCPYD-11 (kardex por token y resumen mensual RRHH).
/// </summary>
public sealed class KardexUseCasesTests
{
    private readonly Mock<IMemberRepository> _memberRepo = new();
    private readonly Mock<IUserRepository> _userRepo = new();
    private readonly Mock<IAffiliationRepository> _affiliationRepo = new();
    private readonly Mock<IRefreshTokenRepository> _refreshRepo = new();
    private readonly Mock<IContributionPauseRepository> _pauseRepo = new();
    private readonly Mock<IFiscalYearRepository> _fiscalYearRepo = new();
    private readonly Mock<IKardexRepository> _kardexRepo = new();
    private readonly Mock<IUnitOfWork> _uow = new();
    private readonly Mock<ICurrentUserService> _currentUser = new();
    private readonly Mock<IDateTimeProvider> _clock = new();
    private readonly DateTime _now = new(2026, 7, 26, 14, 0, 0, DateTimeKind.Utc);
    private readonly FiscalYear _activeFy = FiscalYear.Create(1, "2026-2027", new DateOnly(2026, 6, 1), new DateOnly(2027, 5, 31));

    public KardexUseCasesTests()
    {
        _clock.Setup(c => c.UtcNow).Returns(_now);
        _clock.Setup(c => c.LaPazToday).Returns(new DateOnly(2026, 7, 26));
        _currentUser.Setup(c => c.UserId).Returns(Guid.CreateVersion7());
        _currentUser.Setup(c => c.Role).Returns(UserRole.ADMINISTRADOR);
        _fiscalYearRepo.Setup(r => r.GetActiveAsync(It.IsAny<CancellationToken>())).ReturnsAsync(_activeFy);
        _uow.Setup(u => u.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task<KardexOperationResponse>>>(), It.IsAny<CancellationToken>()))
            .Returns<Func<CancellationToken, Task<KardexOperationResponse>>, CancellationToken>((fn, ct) => fn(ct));
        _uow.Setup(u => u.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task<FinalWithdrawalResponse>>>(), It.IsAny<CancellationToken>()))
            .Returns<Func<CancellationToken, Task<FinalWithdrawalResponse>>, CancellationToken>((fn, ct) => fn(ct));
    }

    [Fact]
    public async Task RegisterManualContribution_ShouldRejectDuplicatePeriod()
    {
        var member = Member.Create(Guid.CreateVersion7(), "c", null, "h", "f", "l", null, 100m, null, _now);
        var aff = Affiliation.CreateNew(member.Id, 1, 2026, 6, 150m, null, _now);

        _memberRepo.Setup(r => r.GetByIdAsync(member.Id, It.IsAny<CancellationToken>())).ReturnsAsync(member);
        _affiliationRepo.Setup(r => r.GetActiveByMemberIdForUpdateAsync(member.Id, It.IsAny<CancellationToken>())).ReturnsAsync(aff);
        _kardexRepo.Setup(r => r.HasActiveContributionInPeriodAsync(aff.Id, 2026, 7, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var useCase = new RegisterManualContributionUseCase(
            _memberRepo.Object, _affiliationRepo.Object, _fiscalYearRepo.Object,
            _kardexRepo.Object, _uow.Object, _currentUser.Object, _clock.Object);

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            useCase.ExecuteAsync(member.Id, new RegisterManualContributionRequest(2026, 7, 100m, null, "Caja")));
        Assert.Equal(ErrorCatalog.Kardex.DuplicatePeriodContribution, ex.Error);
    }

    [Fact]
    public async Task RegisterFinalWithdrawal_ShouldDeactivateUserRevokeTokensAndCancelPauses()
    {
        var user = User.Create("c", null, "h", "e", "eh", true, "pw", false, UserRole.SOCIO, _now);
        var member = Member.Create(user.Id, "c", null, "h", "f", "l", null, 100m, null, _now);
        var aff = Affiliation.CreateNew(member.Id, 1, 2026, 6, 2000.27m, null, _now);

        _memberRepo.Setup(r => r.GetByIdAsync(member.Id, It.IsAny<CancellationToken>())).ReturnsAsync(member);
        _userRepo.Setup(r => r.GetByIdAsync(user.Id, It.IsAny<CancellationToken>())).ReturnsAsync(user);
        _affiliationRepo.Setup(r => r.GetActiveByMemberIdForUpdateAsync(member.Id, It.IsAny<CancellationToken>())).ReturnsAsync(aff);

        var useCase = new RegisterFinalWithdrawalUseCase(
            _memberRepo.Object, _userRepo.Object, _affiliationRepo.Object, _refreshRepo.Object,
            _pauseRepo.Object, _fiscalYearRepo.Object, _kardexRepo.Object, _uow.Object, _currentUser.Object, _clock.Object);

        var res = await useCase.ExecuteAsync(member.Id, new FinalWithdrawalRequest(null, "Jubilación #89"));

        Assert.Equal("RETIRADA_RECUPERABLE", res.AffiliationStatus);
        Assert.Equal(2000.27m, res.LiquidatedAmount);
        Assert.Equal(1000.14m, res.MinimumRecoveryAmount);
        Assert.False(user.IsActive);
        _refreshRepo.Verify(r => r.RevokeAllByUserIdAsync(user.Id, It.IsAny<CancellationToken>()), Times.Once);
        _pauseRepo.Verify(p => p.CancelAllActiveByAffiliationIdAsync(aff.Id, It.IsAny<Guid>(), _now, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetMemberKardex_ShouldPaginateByTokenAndComputeSummary()
    {
        var member = Member.Create(Guid.CreateVersion7(), "c", null, "h", "f", "l", null, 100m, null, _now);
        var aff = Affiliation.CreateNew(member.Id, 1, 2026, 6, 150m, null, _now);

        var m1 = KardexMovement.Create(aff.Id, 1, new DateOnly(2026, 6, 1), 2026, 6, KardexMovementType.APORTE_INICIAL, 150m, 0m, 150m, null, null, null, null, _now);
        var m2 = KardexMovement.Create(aff.Id, 1, new DateOnly(2026, 7, 25), 2026, 7, KardexMovementType.APORTE_MENSUAL, 100m, 150m, 250m, null, null, null, null, _now);
        var m3 = KardexMovement.Create(aff.Id, 1, new DateOnly(2026, 8, 28), 2026, 8, KardexMovementType.INTERES_TRIMESTRAL, 2.50m, 250m, 252.50m, 4.0000m, null, null, null, _now);

        _memberRepo.Setup(r => r.GetByIdAsync(member.Id, It.IsAny<CancellationToken>())).ReturnsAsync(member);
        _affiliationRepo.Setup(r => r.GetByMemberIdAsync(member.Id, It.IsAny<CancellationToken>())).ReturnsAsync([aff]);
        _kardexRepo.Setup(r => r.GetByAffiliationAndFiscalYearAsync(aff.Id, 1, It.IsAny<CancellationToken>())).ReturnsAsync([m1, m2, m3]);
        _kardexRepo.Setup(r => r.GetPagedAsync(aff.Id, 1, null, null, null, 3, It.IsAny<CancellationToken>())).ReturnsAsync([m1, m2, m3]);

        var useCase = new GetMemberKardexUseCase(
            _memberRepo.Object, _affiliationRepo.Object, _fiscalYearRepo.Object, _kardexRepo.Object, _currentUser.Object);

        var page1 = await useCase.ExecuteAsync(member.Id, null, null, null, 2, null);
        Assert.Equal(2, page1.Items.Count);
        Assert.True(page1.HasMore);
        Assert.NotNull(page1.NextPageToken);
        Assert.Equal(250.00m, page1.Summary.TotalContributions);
        Assert.Equal(2.50m, page1.Summary.TotalInterest);
        Assert.Equal(252.50m, page1.Summary.CurrentBalance);

        // Token inválido -> 400 VALIDACION_FALLIDA
        var badEx = await Assert.ThrowsAsync<DomainException>(() =>
            useCase.ExecuteAsync(member.Id, null, null, null, 50, "bad-token"));
        Assert.Equal(ErrorCatalog.Common.ValidationFailed, badEx.Error);
    }

    [Fact]
    public async Task GetMonthlySummary_ShouldAggregateContributorsPausedReversalsWithdrawalsAndInterest()
    {
        var aff1 = Guid.CreateVersion7();
        var aff2 = Guid.CreateVersion7();
        var pause = ContributionPause.CreateFromDateIndefinite(aff2, 2026, 6, "Licencia", Guid.CreateVersion7(), _now);

        _kardexRepo.Setup(r => r.GetByFiscalYearAsync(1, null, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync([
                KardexMovement.Create(aff1, 1, new DateOnly(2026, 6, 25), 2026, 6, KardexMovementType.APORTE_MENSUAL, 100m, 0m, 100m, null, null, null, null, _now),
                KardexMovement.Create(aff1, 1, new DateOnly(2026, 6, 26), 2026, 6, KardexMovementType.EXTORNO_APORTE, -100m, 100m, 0m, null, null, null, null, _now),
                KardexMovement.Create(aff2, 1, new DateOnly(2026, 6, 27), 2026, 6, KardexMovementType.RETIRO_PARCIAL, -50m, 200m, 150m, null, null, null, null, _now)
            ]);
        _pauseRepo.Setup(r => r.GetActivePausesAsync(It.IsAny<CancellationToken>())).ReturnsAsync([pause]);

        var useCase = new GetMonthlySummaryUseCase(_fiscalYearRepo.Object, _kardexRepo.Object, _pauseRepo.Object);
        var summary = await useCase.ExecuteAsync(null, null, null);

        Assert.Single(summary.Months);
        var june = summary.Months[0];
        Assert.Equal(1, june.ContributingMembersCount);
        Assert.Equal(1, june.PausedMembersCount);
        Assert.Equal(100.00m, june.TotalContributionsAmount);
        Assert.Equal(1, june.ReversalsCount);
        Assert.Equal(-100.00m, june.TotalReversalsAmount);
        Assert.Equal(-50.00m, june.TotalWithdrawalsAmount);
    }
}
