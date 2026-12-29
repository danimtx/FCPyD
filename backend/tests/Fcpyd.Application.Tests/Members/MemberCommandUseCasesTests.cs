using Fcpyd.Application.DTOs.Members;
using Fcpyd.Application.Ports.Persistence;
using Fcpyd.Application.Ports.Services;
using Fcpyd.Application.UseCases.Members;
using Fcpyd.Domain.Entities;
using Fcpyd.Domain.Enums;
using Fcpyd.Domain.Errors;
using Fcpyd.Domain.Exceptions;
using Moq;

namespace Fcpyd.Application.Tests.Members;

/// <summary>
/// Pruebas unitarias de FCPYD-4: alta con APORTE_INICIAL y phone cifrado, permisos PUT y reingreso.
/// </summary>
public sealed class MemberCommandUseCasesTests
{
    private readonly Mock<IUserRepository> _userRepo = new();
    private readonly Mock<IMemberRepository> _memberRepo = new();
    private readonly Mock<IAffiliationRepository> _affiliationRepo = new();
    private readonly Mock<IFiscalYearRepository> _fiscalYearRepo = new();
    private readonly Mock<IKardexRepository> _kardexRepo = new();
    private readonly Mock<IUnitOfWork> _uow = new();
    private readonly Mock<IPasswordHasher> _passwordHasher = new();
    private readonly Mock<IPiiEncryptionService> _pii = new();
    private readonly Mock<IBlindIndexService> _blindIndex = new();
    private readonly Mock<IMemberSearchCacheService> _cache = new();
    private readonly Mock<ICurrentUserService> _currentUser = new();
    private readonly Mock<IDateTimeProvider> _clock = new();
    private readonly DateTime _now = new(2026, 6, 15, 14, 0, 0, DateTimeKind.Utc);

    public MemberCommandUseCasesTests()
    {
        _clock.Setup(c => c.UtcNow).Returns(_now);
        _clock.Setup(c => c.LaPazToday).Returns(new DateOnly(2026, 6, 15));
        _currentUser.Setup(c => c.UserId).Returns(Guid.CreateVersion7());
        _currentUser.Setup(c => c.Role).Returns(UserRole.OPERADOR);
        _pii.Setup(p => p.Encrypt(It.IsAny<string>())).Returns<string>(s => $"enc:{s}");
        _pii.Setup(p => p.EncryptNullable(It.IsAny<string?>())).Returns<string?>(s => s is null ? null : $"enc:{s}");
        _pii.Setup(p => p.DecryptNullable(It.IsAny<string?>())).Returns<string?>(s => s?.Replace("enc:", string.Empty));
        _blindIndex.Setup(b => b.ComputeHash(It.IsAny<string>())).Returns<string>(s => $"h:{s}");
        _passwordHasher.Setup(h => h.Hash(It.IsAny<string>())).Returns<string>(s => $"bc:{s}");

        _uow.Setup(u => u.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task>>(), It.IsAny<CancellationToken>()))
            .Returns<Func<CancellationToken, Task>, CancellationToken>((fn, ct) => fn(ct));
        _uow.Setup(u => u.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task<CreateMemberResponse>>>(), It.IsAny<CancellationToken>()))
            .Returns<Func<CancellationToken, Task<CreateMemberResponse>>, CancellationToken>((fn, ct) => fn(ct));
        _uow.Setup(u => u.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task<RejoinMemberResponse>>>(), It.IsAny<CancellationToken>()))
            .Returns<Func<CancellationToken, Task<RejoinMemberResponse>>, CancellationToken>((fn, ct) => fn(ct));
    }

    [Fact]
    public async Task CreateMember_ShouldCreateUserMemberAffiliationInitialKardexAndInvalidateCache()
    {
        var fy = FiscalYear.Create(1, "2026-2027", new DateOnly(2026, 6, 1), new DateOnly(2027, 5, 31));
        _fiscalYearRepo.Setup(r => r.GetActiveAsync(It.IsAny<CancellationToken>())).ReturnsAsync(fy);

        var useCase = new CreateMemberUseCase(
            _userRepo.Object, _memberRepo.Object, _affiliationRepo.Object, _fiscalYearRepo.Object,
            _kardexRepo.Object, _uow.Object, _passwordHasher.Object, _pii.Object, _blindIndex.Object,
            _cache.Object, _currentUser.Object, _clock.Object);

        var res = await useCase.ExecuteAsync(new CreateMemberRequest(
            "7179895", "1d", "Abigail", "Aban", "abigail@uajms.edu.bo", "72912345", 100.00m, null, 2026, 6));

        Assert.Equal("7179895", res.Ci);
        Assert.Equal("1D", res.Complement);
        Assert.Equal("72912345", res.Phone);
        Assert.Equal(150.00m, res.CurrentBalance);
        Assert.NotEqual(Guid.Empty, res.Id);
        Assert.NotEqual(Guid.Empty, res.UserId);
        Assert.NotEqual(Guid.Empty, res.AffiliationId);

        _kardexRepo.Verify(k => k.AddAsync(
            It.Is<KardexMovement>(m => m.MovementType == KardexMovementType.APORTE_INICIAL && m.Amount == 150.00m),
            It.IsAny<CancellationToken>()), Times.Once);
        _cache.Verify(c => c.Invalidate(), Times.Once);
    }

    [Fact]
    public async Task UpdateMember_ShouldForbidOperatorChangingSensitiveFields()
    {
        var user = User.Create("enc:7179895", null, "h:7179895|", "enc:a@u.bo", "h:a@u.bo", true, "pw", false, UserRole.SOCIO, _now);
        var member = Member.Create(user.Id, "enc:7179895", null, "h:7179895|", "enc:Abigail", "enc:Aban", null, 100.00m, null, _now);

        _memberRepo.Setup(r => r.GetByIdAsync(member.Id, It.IsAny<CancellationToken>())).ReturnsAsync(member);
        _userRepo.Setup(r => r.GetByIdAsync(user.Id, It.IsAny<CancellationToken>())).ReturnsAsync(user);

        var useCase = new UpdateMemberUseCase(
            _memberRepo.Object, _userRepo.Object, _uow.Object, _pii.Object,
            _blindIndex.Object, _cache.Object, _currentUser.Object, _clock.Object);

        // Operador intentando cambiar C.I. -> 403 SIN_PERMISOS
        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            useCase.ExecuteAsync(member.Id, new UpdateMemberRequest("9999999", null, "Abigail", "Aban", "a@u.bo", "72912345")));
        Assert.Equal(ErrorCatalog.Common.Forbidden, ex.Error);
    }

    [Fact]
    public async Task RejoinMember_NewAffiliation_ShouldClosePreviousPermanentlyAndCreateSecondAffiliation()
    {
        var user = User.Create("enc:7179895", null, "h:7179895|", "enc:a@u.bo", "h:a@u.bo", true, "pw", false, UserRole.SOCIO, _now);
        user.Deactivate(_now);
        var member = Member.Create(user.Id, "enc:7179895", null, "h:7179895|", "enc:Abigail", "enc:Aban", null, 100.00m, null, _now);
        var prevAff = Affiliation.CreateNew(member.Id, 1, 2024, 6, 1000.00m, null, _now);
        prevAff.ApplyFinalWithdrawal(_now);

        var fy = FiscalYear.Create(1, "2026-2027", new DateOnly(2026, 6, 1), new DateOnly(2027, 5, 31));

        _fiscalYearRepo.Setup(r => r.GetActiveAsync(It.IsAny<CancellationToken>())).ReturnsAsync(fy);
        _memberRepo.Setup(r => r.GetByIdAsync(member.Id, It.IsAny<CancellationToken>())).ReturnsAsync(member);
        _userRepo.Setup(r => r.GetByIdAsync(user.Id, It.IsAny<CancellationToken>())).ReturnsAsync(user);
        _affiliationRepo.Setup(r => r.GetByMemberIdForUpdateAsync(member.Id, It.IsAny<CancellationToken>())).ReturnsAsync([prevAff]);

        var useCase = new RejoinMemberUseCase(
            _memberRepo.Object, _userRepo.Object, _affiliationRepo.Object, _fiscalYearRepo.Object,
            _kardexRepo.Object, _uow.Object, _cache.Object, _currentUser.Object, _clock.Object);

        var res = await useCase.ExecuteAsync(member.Id, new RejoinMemberRequest("NEW_AFFILIATION", 150.00m, 120.00m, 2026, 6));

        Assert.Equal(AffiliationStatus.CERRADA_DEFINITIVAMENTE, prevAff.Status);
        Assert.Equal(2, res.AffiliationNumber);
        Assert.Equal(150.00m, res.CurrentBalance);
        Assert.False(res.GracePeriodCompleted);
        Assert.True(user.IsActive);
        _cache.Verify(c => c.Invalidate(), Times.Once);
    }
}
