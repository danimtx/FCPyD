using Fcpyd.Application.Common.Pagination;
using Fcpyd.Application.Common.Text;
using Fcpyd.Application.DTOs.Members;
using Fcpyd.Application.Ports.Persistence;
using Fcpyd.Application.Ports.Services;
using Fcpyd.Domain.Enums;
using Fcpyd.Domain.Errors;
using Fcpyd.Domain.Exceptions;
using Fcpyd.Domain.ValueObjects;

namespace Fcpyd.Application.UseCases.Members;

/// <summary>
/// Lista el padrón de socios con búsqueda instantánea en memoria (insensible a mayúsculas/acentos),
/// filtro de estado y paginación por token/cursor opaco Base64URL.
/// </summary>
public sealed class ListMembersUseCase
{
    public const string CursorKind = "members";

    private sealed record MemberListCursor(string LastName, string FirstName, Guid Id);

    private readonly IMemberSearchCacheService _searchCache;
    private readonly IMemberRepository _memberRepository;

    public ListMembersUseCase(
        IMemberSearchCacheService searchCache,
        IMemberRepository memberRepository)
    {
        _searchCache = searchCache;
        _memberRepository = memberRepository;
    }

    public async Task<CursorPagedResponse<MemberListItemDto>> ExecuteAsync(
        string? query,
        string? status,
        int? pageSize,
        string? pageToken,
        CancellationToken cancellationToken = default)
    {
        var validatedPageSize = CursorTokenSerializer.ValidatePageSize(pageSize, defaultPageSize: 25, maxPageSize: 100);

        AffiliationStatus? statusFilter = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!Enum.TryParse<AffiliationStatus>(status.Trim(), ignoreCase: true, out var parsedStatus))
            {
                throw new DomainException(
                    ErrorCatalog.Common.ValidationFailed,
                    validationErrors: new Dictionary<string, string[]>
                    {
                        ["status"] = ["El estado debe ser ACTIVA, RETIRADA_RECUPERABLE o CERRADA_DEFINITIVAMENTE."]
                    });
            }

            statusFilter = parsedStatus;
        }

        MemberListCursor? cursor = null;
        if (!string.IsNullOrWhiteSpace(pageToken))
        {
            cursor = CursorTokenSerializer.Decode<MemberListCursor>(pageToken, CursorKind);
        }

        var decryptedPii = await _searchCache.GetAllDecryptedPiiAsync(cancellationToken);
        var snapshots = await _memberRepository.GetFinancialSnapshotsAsync(cancellationToken);
        var snapshotMap = snapshots.ToDictionary(s => s.MemberId);

        var normalizedQuery = SearchTextNormalizer.Normalize(query);
        var queryTokens = string.IsNullOrEmpty(normalizedQuery)
            ? Array.Empty<string>()
            : normalizedQuery.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        var matched = new List<MemberListItemDto>(decryptedPii.Count);

        foreach (var pii in decryptedPii)
        {
            if (!snapshotMap.TryGetValue(pii.MemberId, out var snap))
                continue;

            if (statusFilter.HasValue && snap.AffiliationStatus != statusFilter.Value)
                continue;

            if (queryTokens.Length > 0 && !queryTokens.All(t => pii.NormalizedSearchKey.Contains(t, StringComparison.Ordinal)))
                continue;

            matched.Add(new MemberListItemDto(
                Id: pii.MemberId,
                Ci: pii.Ci,
                Complement: pii.Complement,
                FirstName: pii.FirstName,
                LastName: pii.LastName,
                MonthlyFee: Money.Round(snap.MonthlyFee),
                JoinYear: snap.JoinYear,
                JoinMonth: snap.JoinMonth,
                AffiliationStatus: snap.AffiliationStatus.ToString(),
                HasActiveContributionPause: snap.HasActiveContributionPause,
                CurrentBalance: Money.Round(snap.CurrentBalance)));
        }

        var ordered = matched
            .OrderBy(m => m.LastName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(m => m.FirstName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(m => m.Id)
            .AsEnumerable();

        if (cursor is not null)
        {
            ordered = ordered.Where(m => CompareWithCursor(m, cursor) > 0);
        }

        var pagePlusOne = ordered.Take(validatedPageSize + 1).ToList();
        var hasMore = pagePlusOne.Count > validatedPageSize;
        var items = hasMore ? pagePlusOne.Take(validatedPageSize).ToList() : pagePlusOne;

        string? nextPageToken = null;
        if (hasMore && items.Count > 0)
        {
            var last = items[^1];
            nextPageToken = CursorTokenSerializer.Encode(
                CursorKind,
                new MemberListCursor(last.LastName, last.FirstName, last.Id));
        }

        return new CursorPagedResponse<MemberListItemDto>(items, validatedPageSize, nextPageToken, hasMore);
    }

    private static int CompareWithCursor(MemberListItemDto item, MemberListCursor cursor)
    {
        var lastCmp = StringComparer.OrdinalIgnoreCase.Compare(item.LastName, cursor.LastName);
        if (lastCmp != 0) return lastCmp;

        var firstCmp = StringComparer.OrdinalIgnoreCase.Compare(item.FirstName, cursor.FirstName);
        if (firstCmp != 0) return firstCmp;

        return item.Id.CompareTo(cursor.Id);
    }
}

/// <summary>
/// Obtiene la ficha completa del socio con PII descifrada (incluyendo phone),
/// afiliación activa y resumen financiero de la gestión actual a 2 decimales.
/// </summary>
public sealed class GetMemberByIdUseCase
{
    private readonly IMemberRepository _memberRepository;
    private readonly IUserRepository _userRepository;
    private readonly IAffiliationRepository _affiliationRepository;
    private readonly IFiscalYearRepository _fiscalYearRepository;
    private readonly IKardexRepository _kardexRepository;
    private readonly IPiiEncryptionService _piiEncryption;

    public GetMemberByIdUseCase(
        IMemberRepository memberRepository,
        IUserRepository userRepository,
        IAffiliationRepository affiliationRepository,
        IFiscalYearRepository fiscalYearRepository,
        IKardexRepository kardexRepository,
        IPiiEncryptionService piiEncryption)
    {
        _memberRepository = memberRepository;
        _userRepository = userRepository;
        _affiliationRepository = affiliationRepository;
        _fiscalYearRepository = fiscalYearRepository;
        _kardexRepository = kardexRepository;
        _piiEncryption = piiEncryption;
    }

    public async Task<MemberDetailDto> ExecuteAsync(Guid memberId, CancellationToken cancellationToken = default)
    {
        var member = await _memberRepository.GetByIdAsync(memberId, cancellationToken)
            ?? throw new DomainException(ErrorCatalog.Members.NotFound);

        var user = await _userRepository.GetByIdAsync(member.UserId, cancellationToken)
            ?? throw new DomainException(ErrorCatalog.Members.NotFound);

        var activeAffiliation = await _affiliationRepository.GetActiveByMemberIdAsync(member.Id, cancellationToken);
        var activeFiscalYear = await _fiscalYearRepository.GetActiveAsync(cancellationToken);

        ActiveAffiliationSummaryDto? affiliationDto = null;
        MemberFiscalYearSummaryDto? summaryDto = null;

        if (activeAffiliation is not null)
        {
            affiliationDto = new ActiveAffiliationSummaryDto(
                Id: activeAffiliation.Id,
                AffiliationNumber: activeAffiliation.AffiliationNumber,
                JoinYear: activeAffiliation.JoinYear,
                JoinMonth: activeAffiliation.JoinMonth,
                Status: activeAffiliation.Status.ToString(),
                GracePeriodCompleted: activeAffiliation.GracePeriodCompleted,
                GraceContributionsCount: activeAffiliation.GraceContributionsCount,
                GraceContributionsAmount: Money.Round(activeAffiliation.GraceContributionsAmount));

            if (activeFiscalYear is not null)
            {
                var movements = await _kardexRepository.GetByAffiliationAndFiscalYearAsync(
                    activeAffiliation.Id,
                    activeFiscalYear.Id,
                    cancellationToken);

                var netSavings = Money.Round(movements
                    .Where(m => m.MovementType is
                        KardexMovementType.APORTE_INICIAL or
                        KardexMovementType.APORTE_MENSUAL or
                        KardexMovementType.APORTE_RECUPERACION or
                        KardexMovementType.EXTORNO_APORTE or
                        KardexMovementType.RETIRO_PARCIAL or
                        KardexMovementType.RETIRO_DEFINITIVO)
                    .Sum(m => m.Amount));

                var interestEarned = Money.Round(movements
                    .Where(m => m.MovementType is
                        KardexMovementType.INTERES_TRIMESTRAL or
                        KardexMovementType.EXTORNO_INTERES)
                    .Sum(m => m.Amount));

                summaryDto = new MemberFiscalYearSummaryDto(
                    FiscalYearCode: activeFiscalYear.Code,
                    NetSavingsThisYear: netSavings,
                    InterestEarnedThisYear: interestEarned,
                    AccumulatedBalance: Money.Round(activeAffiliation.CurrentBalance));
            }
        }

        return new MemberDetailDto(
            Id: member.Id,
            UserId: member.UserId,
            Ci: _piiEncryption.Decrypt(member.CiEncrypted),
            Complement: _piiEncryption.DecryptNullable(member.ComplementEncrypted),
            FirstName: _piiEncryption.Decrypt(member.FirstNameEncrypted),
            LastName: _piiEncryption.Decrypt(member.LastNameEncrypted),
            Email: _piiEncryption.DecryptNullable(user.EmailEncrypted),
            EmailVerified: user.EmailVerified,
            Phone: _piiEncryption.DecryptNullable(member.PhoneEncrypted),
            IsUserActive: user.IsActive,
            MonthlyFee: Money.Round(member.MonthlyFee),
            ActiveAffiliation: affiliationDto,
            CurrentFiscalYearSummary: summaryDto);
    }
}

/// <summary>
/// Lista todos los ciclos históricos de afiliación de un socio indicando elegibilidad de recuperación.
/// </summary>
public sealed class GetMemberAffiliationsUseCase
{
    private readonly IMemberRepository _memberRepository;
    private readonly IAffiliationRepository _affiliationRepository;
    private readonly IPiiEncryptionService _piiEncryption;

    public GetMemberAffiliationsUseCase(
        IMemberRepository memberRepository,
        IAffiliationRepository affiliationRepository,
        IPiiEncryptionService piiEncryption)
    {
        _memberRepository = memberRepository;
        _affiliationRepository = affiliationRepository;
        _piiEncryption = piiEncryption;
    }

    public async Task<MemberAffiliationsResponse> ExecuteAsync(Guid memberId, CancellationToken cancellationToken = default)
    {
        var member = await _memberRepository.GetByIdAsync(memberId, cancellationToken)
            ?? throw new DomainException(ErrorCatalog.Members.NotFound);

        var affiliations = await _affiliationRepository.GetByMemberIdAsync(member.Id, cancellationToken);

        var items = affiliations
            .OrderBy(a => a.AffiliationNumber)
            .Select(a => new AffiliationHistoryItemDto(
                Id: a.Id,
                AffiliationNumber: a.AffiliationNumber,
                JoinYear: a.JoinYear,
                JoinMonth: a.JoinMonth,
                Status: a.Status.ToString(),
                FinalWithdrawalAmount: a.FinalWithdrawalAmount.HasValue ? Money.Round(a.FinalWithdrawalAmount.Value) : null,
                FinalWithdrawalDate: a.FinalWithdrawalDateUtc,
                CurrentBalance: Money.Round(a.CurrentBalance),
                IsRecoverable: a.IsRecoverable))
            .ToList();

        return new MemberAffiliationsResponse(
            MemberId: member.Id,
            Ci: _piiEncryption.Decrypt(member.CiEncrypted),
            Complement: _piiEncryption.DecryptNullable(member.ComplementEncrypted),
            Affiliations: items);
    }
}
