using Fcpyd.Application.DTOs.Members;
using Fcpyd.Application.Ports.Persistence;
using Fcpyd.Application.Ports.Services;
using Fcpyd.Application.UseCases.Members;
using Fcpyd.Domain.Entities;
using Fcpyd.Domain.Errors;
using Fcpyd.Domain.Exceptions;
using Moq;

namespace Fcpyd.Application.Tests.Members;

/// <summary>
/// Pruebas unitarias de FCPYD-5: pausas FROM_DATE_INDEFINITE, SPECIFIC_PERIODS, validación de afiliación activa y DELETE.
/// </summary>
public sealed class ContributionPauseUseCasesTests
{
    private readonly Mock<IMemberRepository> _memberRepo = new();
    private readonly Mock<IAffiliationRepository> _affiliationRepo = new();
    private readonly Mock<IContributionPauseRepository> _pauseRepo = new();
    private readonly Mock<IUnitOfWork> _uow = new();
    private readonly Mock<ICurrentUserService> _currentUser = new();
    private readonly Mock<IDateTimeProvider> _clock = new();
    private readonly DateTime _now = new(2026, 6, 20, 15, 0, 0, DateTimeKind.Utc);

    public ContributionPauseUseCasesTests()
    {
        _clock.Setup(c => c.UtcNow).Returns(_now);
        _currentUser.Setup(c => c.UserId).Returns(Guid.CreateVersion7());
    }

    [Fact]
    public async Task CreatePause_ShouldRequireActiveAffiliationAndCreateBothModes()
    {
        var member = Member.Create(Guid.CreateVersion7(), "c", null, "h", "f", "l", null, 100m, null, _now);
        var aff = Affiliation.CreateNew(member.Id, 1, 2025, 6, 150m, null, _now);

        _memberRepo.Setup(r => r.GetByIdAsync(member.Id, It.IsAny<CancellationToken>())).ReturnsAsync(member);
        _affiliationRepo.Setup(r => r.GetActiveByMemberIdAsync(member.Id, It.IsAny<CancellationToken>())).ReturnsAsync((Affiliation?)null);

        var useCase = new CreateContributionPauseUseCase(
            _memberRepo.Object, _affiliationRepo.Object, _pauseRepo.Object, _uow.Object, _currentUser.Object, _clock.Object);

        // Sin afiliación activa -> 409 SOCIO_SIN_AFILIACION_ACTIVA
        var noAffEx = await Assert.ThrowsAsync<DomainException>(() =>
            useCase.ExecuteAsync(member.Id, new CreateContributionPauseRequest("FROM_DATE_INDEFINITE", 2026, 7, null, "Licencia")));
        Assert.Equal(ErrorCatalog.Members.NoActiveAffiliation, noAffEx.Error);

        // Con afiliación activa -> crea ambos tipos con Guid
        _affiliationRepo.Setup(r => r.GetActiveByMemberIdAsync(member.Id, It.IsAny<CancellationToken>())).ReturnsAsync(aff);

        var res1 = await useCase.ExecuteAsync(member.Id, new CreateContributionPauseRequest("FROM_DATE_INDEFINITE", 2026, 7, null, "Licencia"));
        Assert.NotEqual(Guid.Empty, res1.Id);
        Assert.True(res1.IsActive);

        var res2 = await useCase.ExecuteAsync(member.Id, new CreateContributionPauseRequest("SPECIFIC_PERIODS", null, null, [new PausePeriodDto(2026, 8)], "Licencia 1 mes"));
        Assert.Single(res2.Periods!);
        Assert.True(res2.IsActive);
    }

    [Fact]
    public async Task CancelPause_ShouldDeactivateAndThrow404WhenNotFound()
    {
        var member = Member.Create(Guid.CreateVersion7(), "c", null, "h", "f", "l", null, 100m, null, _now);
        var pause = ContributionPause.CreateFromDateIndefinite(Guid.CreateVersion7(), 2026, 7, "Licencia", Guid.CreateVersion7(), _now);

        _memberRepo.Setup(r => r.GetByIdAsync(member.Id, It.IsAny<CancellationToken>())).ReturnsAsync(member);
        _pauseRepo.Setup(r => r.GetByIdAndMemberIdAsync(pause.Id, member.Id, It.IsAny<CancellationToken>())).ReturnsAsync(pause);

        var useCase = new CancelContributionPauseUseCase(
            _memberRepo.Object, _pauseRepo.Object, _uow.Object, _currentUser.Object, _clock.Object);

        var res = await useCase.ExecuteAsync(member.Id, pause.Id);
        Assert.False(pause.IsActive);
        Assert.False(string.IsNullOrWhiteSpace(res.Message));

        var notFoundEx = await Assert.ThrowsAsync<DomainException>(() =>
            useCase.ExecuteAsync(member.Id, Guid.NewGuid()));
        Assert.Equal(ErrorCatalog.Members.ContributionPauseNotFound, notFoundEx.Error);
    }
}
