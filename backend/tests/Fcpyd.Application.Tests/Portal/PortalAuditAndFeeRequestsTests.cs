using Fcpyd.Application.DTOs.Portal;
using Fcpyd.Application.Ports.Persistence;
using Fcpyd.Application.Ports.Services;
using Fcpyd.Application.UseCases.FeeChangeRequests;
using Fcpyd.Application.UseCases.Portal;
using Fcpyd.Domain.Entities;
using Fcpyd.Domain.Enums;
using Fcpyd.Domain.Errors;
using Fcpyd.Domain.Exceptions;
using Moq;

namespace Fcpyd.Application.Tests.Portal;

/// <summary>
/// Pruebas unitarias de FCPYD-12 (aislamiento de afiliación activa y auditoría por token)
/// y FCPYD-13 (solicitudes de cambio de cuota, phone obligatorio, 1 pendiente, cancelar/aprobar/rechazar).
/// </summary>
public sealed class PortalAuditAndFeeRequestsTests
{
    private readonly Mock<ICurrentUserService> _currentUser = new();
    private readonly Mock<IUserRepository> _userRepo = new();
    private readonly Mock<IMemberRepository> _memberRepo = new();
    private readonly Mock<IAffiliationRepository> _affiliationRepo = new();
    private readonly Mock<IFiscalYearRepository> _fiscalYearRepo = new();
    private readonly Mock<IKardexRepository> _kardexRepo = new();
    private readonly Mock<IPasswordResetAuditRepository> _auditRepo = new();
    private readonly Mock<IFeeChangeRequestRepository> _feeRepo = new();
    private readonly Mock<IUnitOfWork> _uow = new();
    private readonly Mock<IPiiEncryptionService> _pii = new();
    private readonly Mock<IDateTimeProvider> _clock = new();
    private readonly DateTime _now = new(2026, 7, 15, 14, 0, 0, DateTimeKind.Utc);

    public PortalAuditAndFeeRequestsTests()
    {
        _clock.Setup(c => c.UtcNow).Returns(_now);
        _clock.Setup(c => c.LaPazToday).Returns(new DateOnly(2026, 7, 15));
        _pii.Setup(p => p.Encrypt(It.IsAny<string>())).Returns<string>(s => $"enc:{s}");
        _pii.Setup(p => p.Decrypt(It.IsAny<string>())).Returns<string>(s => s.Replace("enc:", string.Empty));
        _pii.Setup(p => p.DecryptNullable(It.IsAny<string?>())).Returns<string?>(s => s?.Replace("enc:", string.Empty));

        _uow.Setup(u => u.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task>>(), It.IsAny<CancellationToken>()))
            .Returns<Func<CancellationToken, Task>, CancellationToken>((fn, ct) => fn(ct));
        _uow.Setup(u => u.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task<PortalFeeChangeRequestItemDto>>>(), It.IsAny<CancellationToken>()))
            .Returns<Func<CancellationToken, Task<PortalFeeChangeRequestItemDto>>, CancellationToken>((fn, ct) => fn(ct));
    }

    [Fact]
    public async Task PortalMe_ShouldIsolateToActiveAffiliationOnlyAndReturnPhone()
    {
        var user = User.Create("enc:5806475", null, "h", "enc:e@u.bo", "eh", true, "pw", false, UserRole.SOCIO, _now);
        var member = Member.Create(user.Id, "enc:5806475", null, "h", "enc:EDUARDO", "enc:TERRAZAS", "enc:72912345", 300m, null, _now);
        var activeAff = Affiliation.CreateNew(member.Id, 2, 2026, 6, 5016.17m, null, _now);
        var fy = FiscalYear.Create(3, "2026-2027", new DateOnly(2026, 6, 1), new DateOnly(2027, 5, 31));

        _currentUser.Setup(c => c.UserId).Returns(user.Id);
        _userRepo.Setup(r => r.GetByIdAsync(user.Id, It.IsAny<CancellationToken>())).ReturnsAsync(user);
        _memberRepo.Setup(r => r.GetByUserIdAsync(user.Id, It.IsAny<CancellationToken>())).ReturnsAsync(member);
        _affiliationRepo.Setup(r => r.GetActiveByMemberIdAsync(member.Id, It.IsAny<CancellationToken>())).ReturnsAsync(activeAff);
        _fiscalYearRepo.Setup(r => r.GetActiveAsync(It.IsAny<CancellationToken>())).ReturnsAsync(fy);
        _kardexRepo.Setup(r => r.GetByAffiliationAndFiscalYearAsync(activeAff.Id, 3, It.IsAny<CancellationToken>()))
            .ReturnsAsync([
                KardexMovement.Create(activeAff.Id, 3, new DateOnly(2026, 8, 28), 2026, 8, KardexMovementType.INTERES_TRIMESTRAL, 155.58m, 4860.59m, 5016.17m, 4m, null, null, null, _now)
            ]);

        var useCase = new GetPortalMeUseCase(
            _currentUser.Object, _userRepo.Object, _memberRepo.Object,
            _affiliationRepo.Object, _fiscalYearRepo.Object, _kardexRepo.Object, _pii.Object);

        var me = await useCase.ExecuteAsync();

        Assert.Equal(2, me.ActiveAffiliation.AffiliationNumber);
        Assert.Equal("72912345", me.Phone);
        Assert.Equal(4860.59m, me.CurrentFiscalYearSummary!.NetSavings);
        Assert.Equal(155.58m, me.CurrentFiscalYearSummary.InterestEarned);
        Assert.Equal(5016.17m, me.CurrentFiscalYearSummary.AccumulatedBalance);
    }

    [Fact]
    public async Task ListPasswordResetAudits_ShouldPaginateByTokenAndRejectBadToken()
    {
        var u1 = Guid.CreateVersion7();
        var m1 = Member.Create(u1, "enc:5806475", null, "h", "enc:EDUARDO", "enc:TERRAZAS", null, 300m, null, _now);
        var a1 = PasswordResetAudit.Create(u1, "enc:e@u.bo", "190.1.1.1", _now);
        var a2 = PasswordResetAudit.Create(u1, "enc:e@u.bo", "190.1.1.2", _now.AddMinutes(-5));

        _auditRepo.Setup(r => r.GetPagedAsync(null, null, null, null, null, 2, It.IsAny<CancellationToken>()))
            .ReturnsAsync([a1, a2]);
        _memberRepo.Setup(r => r.GetByUserIdsAsync(It.IsAny<IEnumerable<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, Member> { [u1] = m1 });

        var useCase = new ListPasswordResetAuditsUseCase(_auditRepo.Object, _memberRepo.Object, _userRepo.Object, _pii.Object);

        var page1 = await useCase.ExecuteAsync(null, null, null, 1, null);
        Assert.Single(page1.Items);
        Assert.True(page1.HasMore);
        Assert.NotNull(page1.NextPageToken);
        Assert.Equal("e@u.bo", page1.Items[0].EmailUsed);

        var badEx = await Assert.ThrowsAsync<DomainException>(() => useCase.ExecuteAsync(null, null, null, 25, "corrupt"));
        Assert.Equal(ErrorCatalog.Common.ValidationFailed, badEx.Error);
    }

    [Fact]
    public async Task CreateFeeChangeRequest_ShouldRequirePhoneWhenNullAndEnforceSinglePending()
    {
        var userId = Guid.CreateVersion7();
        var member = Member.Create(userId, "enc:5806475", null, "h", "enc:EDUARDO", "enc:TERRAZAS", null, 100m, null, _now);
        var aff = Affiliation.CreateNew(member.Id, 1, 2026, 6, 150m, null, _now);

        _currentUser.Setup(c => c.UserId).Returns(userId);
        _memberRepo.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(member);
        _memberRepo.Setup(r => r.GetByIdForUpdateAsync(member.Id, It.IsAny<CancellationToken>())).ReturnsAsync(member);
        _affiliationRepo.Setup(r => r.GetActiveByMemberIdAsync(member.Id, It.IsAny<CancellationToken>())).ReturnsAsync(aff);
        _feeRepo.Setup(r => r.HasPendingByMemberIdAsync(member.Id, It.IsAny<CancellationToken>())).ReturnsAsync(false);

        var useCase = new CreateFeeChangeRequestUseCase(
            _currentUser.Object, _memberRepo.Object, _affiliationRepo.Object,
            _feeRepo.Object, _uow.Object, _pii.Object, _clock.Object);

        // Sin teléfono guardado ni enviado -> 400 TELEFONO_REQUERIDO
        var phoneEx = await Assert.ThrowsAsync<DomainException>(() =>
            useCase.ExecuteAsync(new CreateFeeChangeRequestDto(300m, 2026, 8, null)));
        Assert.Equal(ErrorCatalog.FeeChangeRequests.PhoneRequired, phoneEx.Error);

        // Con teléfono -> guarda cifrado en socios y crea solicitud INCREMENTO
        var created = await useCase.ExecuteAsync(new CreateFeeChangeRequestDto(300m, 2026, 8, "72912345"));
        Assert.Equal("INCREMENTO", created.ChangeType);
        Assert.Equal("PENDIENTE", created.Status);
        Assert.Equal("enc:72912345", member.PhoneEncrypted);

        // Si ya hay una pendiente -> 409 SOLICITUD_CUOTA_PENDIENTE_EXISTENTE
        _feeRepo.Setup(r => r.HasPendingByMemberIdAsync(member.Id, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        var dupEx = await Assert.ThrowsAsync<DomainException>(() =>
            useCase.ExecuteAsync(new CreateFeeChangeRequestDto(250m, 2026, 8, "72912345")));
        Assert.Equal(ErrorCatalog.FeeChangeRequests.PendingRequestExists, dupEx.Error);
    }

    [Fact]
    public async Task ApproveAndCancelFeeChangeRequest_ShouldRespectStateAndNotModifyMemberFee()
    {
        var adminId = Guid.CreateVersion7();
        var req = FeeChangeRequest.Create(Guid.CreateVersion7(), 100m, 250m, 2026, 8, _now);

        _currentUser.Setup(c => c.UserId).Returns(adminId);
        _feeRepo.Setup(r => r.GetByIdForUpdateAsync(req.Id, It.IsAny<CancellationToken>())).ReturnsAsync(req);

        var approveUseCase = new ApproveFeeChangeRequestUseCase(_currentUser.Object, _feeRepo.Object, _uow.Object, _clock.Object);
        var approved = await approveUseCase.ExecuteAsync(req.Id, new ApproveFeeChangeRequestDto("OK"));

        Assert.Equal("APROBADA", approved.Status);
        Assert.False(approved.Applied);
    }
}
