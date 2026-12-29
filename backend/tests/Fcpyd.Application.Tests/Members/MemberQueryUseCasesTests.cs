using Fcpyd.Application.Common.Text;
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
/// Pruebas unitarias de FCPYD-3: buscador insensible a mayúsculas/acentos, paginación por token,
/// ficha con Guid/phone y cálculo de resumen financiero a 2 decimales.
/// </summary>
public sealed class MemberQueryUseCasesTests
{
    private readonly Mock<IMemberSearchCacheService> _searchCache = new();
    private readonly Mock<IMemberRepository> _memberRepo = new();
    private readonly Mock<IUserRepository> _userRepo = new();
    private readonly Mock<IAffiliationRepository> _affiliationRepo = new();
    private readonly Mock<IFiscalYearRepository> _fiscalYearRepo = new();
    private readonly Mock<IKardexRepository> _kardexRepo = new();
    private readonly Mock<IPiiEncryptionService> _pii = new();

    public MemberQueryUseCasesTests()
    {
        _pii.Setup(p => p.Decrypt(It.IsAny<string>())).Returns<string>(s => s.Replace("enc:", string.Empty));
        _pii.Setup(p => p.DecryptNullable(It.IsAny<string?>())).Returns<string?>(s => s?.Replace("enc:", string.Empty));
    }

    [Fact]
    public async Task ListMembers_ShouldSearchCaseAndAccentInsensitivelyAndPaginateByToken()
    {
        var m1 = Guid.CreateVersion7();
        var m2 = Guid.CreateVersion7();
        var m3 = Guid.CreateVersion7();

        _searchCache.Setup(c => c.GetAllDecryptedPiiAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([
                new CachedMemberPii(m1, "1892666", "1D", "María José", "Álvarez Peña", SearchTextNormalizer.Normalize("1892666 1D 1892666-1D María José Álvarez Peña")),
                new CachedMemberPii(m2, "2222222", null, "Carlos", "Benítez", SearchTextNormalizer.Normalize("2222222 Carlos Benítez")),
                new CachedMemberPii(m3, "3333333", "2A", "Ana", "Castro", SearchTextNormalizer.Normalize("3333333 2A 3333333-2A Ana Castro"))
            ]);

        _memberRepo.Setup(r => r.GetFinancialSnapshotsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([
                new MemberFinancialSnapshot(m1, 100.00m, 2024, 6, AffiliationStatus.ACTIVA, false, 1200.50m),
                new MemberFinancialSnapshot(m2, 200.00m, 2024, 7, AffiliationStatus.ACTIVA, true, 2400.00m),
                new MemberFinancialSnapshot(m3, 150.00m, 2024, 8, AffiliationStatus.RETIRADA_RECUPERABLE, false, 0.00m)
            ]);

        var useCase = new ListMembersUseCase(_searchCache.Object, _memberRepo.Object);

        // Búsqueda sin acentos ni mayúsculas encuentra "Álvarez Peña" con complemento "1d"
        var searchResult = await useCase.ExecuteAsync("alvarez 1d", null, 25, null);
        Assert.Single(searchResult.Items);
        Assert.Equal(m1, searchResult.Items[0].Id);
        Assert.False(searchResult.HasMore);
        Assert.Null(searchResult.NextPageToken);

        // Recorrido paginado por pageToken (pageSize = 2 sobre 3 registros)
        var page1 = await useCase.ExecuteAsync(null, null, 2, null);
        Assert.Equal(2, page1.Items.Count);
        Assert.True(page1.HasMore);
        Assert.NotNull(page1.NextPageToken);

        var page2 = await useCase.ExecuteAsync(null, null, 2, page1.NextPageToken);
        Assert.Single(page2.Items);
        Assert.False(page2.HasMore);
        Assert.Null(page2.NextPageToken);

        // Token corrupto -> 400 VALIDACION_FALLIDA
        var badTokenEx = await Assert.ThrowsAsync<DomainException>(() =>
            useCase.ExecuteAsync(null, null, 25, "token-corrupto-$$$"));
        Assert.Equal(ErrorCatalog.Common.ValidationFailed, badTokenEx.Error);
    }

    [Fact]
    public async Task GetMemberById_ShouldReturnDecryptedPhoneGuidIdsAndFinancialSummary()
    {
        var now = DateTime.UtcNow;
        var user = User.Create("enc:1892666", "enc:1D", "cih", "enc:s@u.bo", "mh", true, "pw", false, UserRole.SOCIO, now);
        var member = Member.Create(user.Id, "enc:1892666", "enc:1D", "cih", "enc:ROSMERY", "enc:ALBA", "enc:72912345", 100.00m, null, now);
        var affiliation = Affiliation.CreateNew(member.Id, 1, 2025, 6, 150.00m, null, now);
        var fiscalYear = FiscalYear.Create(1, "2026-2027", new DateOnly(2026, 6, 1), new DateOnly(2027, 5, 31));

        _memberRepo.Setup(r => r.GetByIdAsync(member.Id, It.IsAny<CancellationToken>())).ReturnsAsync(member);
        _userRepo.Setup(r => r.GetByIdAsync(user.Id, It.IsAny<CancellationToken>())).ReturnsAsync(user);
        _affiliationRepo.Setup(r => r.GetActiveByMemberIdAsync(member.Id, It.IsAny<CancellationToken>())).ReturnsAsync(affiliation);
        _fiscalYearRepo.Setup(r => r.GetActiveAsync(It.IsAny<CancellationToken>())).ReturnsAsync(fiscalYear);
        _kardexRepo.Setup(r => r.GetByAffiliationAndFiscalYearAsync(affiliation.Id, fiscalYear.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync([
                KardexMovement.Create(affiliation.Id, 1, new DateOnly(2026, 6, 25), 2026, 6, KardexMovementType.APORTE_INICIAL, 150.00m, 0.00m, 150.00m, null, null, null, null, now),
                KardexMovement.Create(affiliation.Id, 1, new DateOnly(2026, 8, 28), 2026, 8, KardexMovementType.INTERES_TRIMESTRAL, 12.345m, 150.00m, 162.35m, 4.0000m, null, null, null, now)
            ]);

        var useCase = new GetMemberByIdUseCase(
            _memberRepo.Object, _userRepo.Object, _affiliationRepo.Object,
            _fiscalYearRepo.Object, _kardexRepo.Object, _pii.Object);

        var detail = await useCase.ExecuteAsync(member.Id);

        Assert.Equal(member.Id, detail.Id);
        Assert.Equal(user.Id, detail.UserId);
        Assert.Equal("72912345", detail.Phone);
        Assert.NotNull(detail.CurrentFiscalYearSummary);
        Assert.Equal(150.00m, detail.CurrentFiscalYearSummary.NetSavingsThisYear);
        Assert.Equal(12.35m, detail.CurrentFiscalYearSummary.InterestEarnedThisYear);
    }
}
