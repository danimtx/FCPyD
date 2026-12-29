using Fcpyd.Application.Common.Pagination;
using Fcpyd.Application.DTOs.Kardex;
using Fcpyd.Application.Ports.Persistence;
using Fcpyd.Application.Ports.Services;
using Fcpyd.Domain.Entities;
using Fcpyd.Domain.Enums;
using Fcpyd.Domain.Errors;
using Fcpyd.Domain.Exceptions;
using Fcpyd.Domain.ValueObjects;

namespace Fcpyd.Application.UseCases.Kardex;

/// <summary>
/// Consulta el historial cronológico inmutable del Kardex de un socio con paginación por token
/// y resumen financiero completo de la gestión a 2 decimales.
/// </summary>
public sealed class GetMemberKardexUseCase
{
    public const string CursorKind = "kardex";
    private sealed record KardexCursor(DateOnly LastDate, long LastId);

    private readonly IMemberRepository _memberRepository;
    private readonly IAffiliationRepository _affiliationRepository;
    private readonly IFiscalYearRepository _fiscalYearRepository;
    private readonly IKardexRepository _kardexRepository;
    private readonly ICurrentUserService _currentUser;

    public GetMemberKardexUseCase(
        IMemberRepository memberRepository,
        IAffiliationRepository affiliationRepository,
        IFiscalYearRepository fiscalYearRepository,
        IKardexRepository kardexRepository,
        ICurrentUserService currentUser)
    {
        _memberRepository = memberRepository;
        _affiliationRepository = affiliationRepository;
        _fiscalYearRepository = fiscalYearRepository;
        _kardexRepository = kardexRepository;
        _currentUser = currentUser;
    }

    public async Task<MemberKardexResponse> ExecuteAsync(
        Guid memberId,
        long? fiscalYearId,
        Guid? affiliationId,
        string? type,
        int? pageSize,
        string? pageToken,
        CancellationToken cancellationToken = default)
    {
        var member = await _memberRepository.GetByIdAsync(memberId, cancellationToken)
            ?? throw new DomainException(ErrorCatalog.Members.NotFound);

        var affiliations = await _affiliationRepository.GetByMemberIdAsync(member.Id, cancellationToken);
        Affiliation targetAffiliation;

        if (affiliationId.HasValue)
        {
            targetAffiliation = affiliations.FirstOrDefault(a => a.Id == affiliationId.Value)
                ?? throw new DomainException(ErrorCatalog.Members.NotFound, "La afiliación indicada no pertenece al socio.");

            if (targetAffiliation.Status != AffiliationStatus.ACTIVA && _currentUser.Role != UserRole.ADMINISTRADOR)
            {
                throw new DomainException(
                    ErrorCatalog.Common.Forbidden,
                    "Solo un Administrador puede consultar el Kardex de afiliaciones históricas.");
            }
        }
        else
        {
            targetAffiliation = affiliations
                .OrderByDescending(a => a.Status == AffiliationStatus.ACTIVA)
                .ThenByDescending(a => a.AffiliationNumber)
                .FirstOrDefault()
                ?? throw new DomainException(ErrorCatalog.Members.NoActiveAffiliation);
        }

        return await ExecuteForAffiliationAsync(
            member.Id,
            targetAffiliation,
            fiscalYearId,
            type,
            pageSize,
            pageToken,
            requireParticipation: false,
            cancellationToken);
    }

    /// <summary>Método reutilizable desde Portal del Socio (FCPYD-12) para su afiliación activa.</summary>
    public async Task<MemberKardexResponse> ExecuteForAffiliationAsync(
        Guid memberId,
        Affiliation affiliation,
        long? fiscalYearId,
        string? type,
        int? pageSize,
        string? pageToken,
        bool requireParticipation,
        CancellationToken cancellationToken = default)
    {
        var validatedPageSize = CursorTokenSerializer.ValidatePageSize(pageSize, defaultPageSize: 50, maxPageSize: 100);

        KardexMovementType? typeFilter = null;
        if (!string.IsNullOrWhiteSpace(type))
        {
            if (!Enum.TryParse<KardexMovementType>(type.Trim(), ignoreCase: true, out var parsedType))
            {
                throw new DomainException(
                    ErrorCatalog.Common.ValidationFailed,
                    validationErrors: new Dictionary<string, string[]>
                    {
                        ["type"] = ["El tipo de movimiento especificado no es válido."]
                    });
            }

            typeFilter = parsedType;
        }

        KardexCursor? cursor = null;
        if (!string.IsNullOrWhiteSpace(pageToken))
        {
            cursor = CursorTokenSerializer.Decode<KardexCursor>(pageToken, CursorKind);
        }

        FiscalYear fiscalYear;
        if (fiscalYearId.HasValue)
        {
            fiscalYear = await _fiscalYearRepository.GetByIdAsync(fiscalYearId.Value, cancellationToken)
                ?? throw new DomainException(ErrorCatalog.FiscalYears.NotFound);
        }
        else
        {
            fiscalYear = await _fiscalYearRepository.GetActiveAsync(cancellationToken)
                ?? throw new DomainException(ErrorCatalog.Kardex.ActiveFiscalYearNotFound);
        }

        var allFiscalYearMovements = await _kardexRepository.GetByAffiliationAndFiscalYearAsync(
            affiliation.Id,
            fiscalYear.Id,
            cancellationToken);

        if (requireParticipation && allFiscalYearMovements.Count == 0 && fiscalYear.IsClosed)
        {
            throw new DomainException(ErrorCatalog.Documents.CertificateWithoutMovements);
        }

        var summary = await BuildSummaryAsync(affiliation.Id, fiscalYear, allFiscalYearMovements, cancellationToken);

        var pagedPlusOne = await _kardexRepository.GetPagedAsync(
            affiliation.Id,
            fiscalYear.Id,
            typeFilter,
            cursor?.LastDate,
            cursor?.LastId,
            validatedPageSize + 1,
            cancellationToken);

        var hasMore = pagedPlusOne.Count > validatedPageSize;
        var items = (hasMore ? pagedPlusOne.Take(validatedPageSize) : pagedPlusOne)
            .Select(m => new KardexMovementItemDto(
                Id: m.Id,
                MovementDate: m.MovementDate,
                PeriodYear: m.PeriodYear,
                PeriodMonth: m.PeriodMonth,
                MovementType: m.MovementType.ToString(),
                Amount: Money.Round(m.Amount),
                PreviousBalance: Money.Round(m.PreviousBalance),
                ResultingBalance: Money.Round(m.ResultingBalance),
                AppliedRate: m.AppliedRate,
                OriginMovementId: m.OriginMovementId,
                Observation: m.Observation,
                CreatedBy: m.CreatedBy,
                CreatedAt: m.CreatedAtUtc))
            .ToList();

        string? nextPageToken = null;
        if (hasMore && items.Count > 0)
        {
            var last = items[^1];
            nextPageToken = CursorTokenSerializer.Encode(CursorKind, new KardexCursor(last.MovementDate, last.Id));
        }

        return new MemberKardexResponse(
            MemberId: memberId,
            AffiliationId: affiliation.Id,
            FiscalYearCode: fiscalYear.Code,
            Summary: summary,
            Items: items,
            PageSize: validatedPageSize,
            NextPageToken: nextPageToken,
            HasMore: hasMore);
    }

    private async Task<KardexSummaryDto> BuildSummaryAsync(
        Guid affiliationId,
        FiscalYear fiscalYear,
        IReadOnlyList<KardexMovement> movements,
        CancellationToken cancellationToken)
    {
        var openingBalance = movements.Count > 0
            ? Money.Round(movements[0].PreviousBalance)
            : Money.Round(await _kardexRepository.GetLastBalanceBeforeFiscalYearAsync(affiliationId, fiscalYear.StartDate, cancellationToken));

        var totalContributions = Money.Round(movements
            .Where(m => m.MovementType is
                KardexMovementType.APORTE_INICIAL or
                KardexMovementType.APORTE_MENSUAL or
                KardexMovementType.APORTE_RECUPERACION or
                KardexMovementType.EXTORNO_APORTE)
            .Sum(m => m.Amount));

        var totalInterest = Money.Round(movements
            .Where(m => m.MovementType is
                KardexMovementType.INTERES_TRIMESTRAL or
                KardexMovementType.EXTORNO_INTERES)
            .Sum(m => m.Amount));

        var totalSurplus = Money.Round(movements
            .Where(m => m.MovementType == KardexMovementType.EXCEDENTE_ANUAL)
            .Sum(m => m.Amount));

        var totalDiscounts = Money.Round(movements
            .Where(m => m.MovementType == KardexMovementType.DESCUENTO_ANUAL)
            .Sum(m => m.Amount));

        var totalWithdrawals = Money.Round(movements
            .Where(m => m.MovementType is
                KardexMovementType.RETIRO_PARCIAL or
                KardexMovementType.RETIRO_DEFINITIVO)
            .Sum(m => m.Amount));

        var currentBalance = movements.Count > 0
            ? Money.Round(movements[^1].ResultingBalance)
            : openingBalance;

        return new KardexSummaryDto(
            OpeningBalance: openingBalance,
            TotalContributions: totalContributions,
            TotalInterest: totalInterest,
            TotalSurplus: totalSurplus,
            TotalDiscounts: totalDiscounts,
            TotalWithdrawals: totalWithdrawals,
            CurrentBalance: currentBalance);
    }
}

/// <summary>
/// Calcula el resumen mensual consolidado del fondo para conciliación contra planillas RRHH.
/// </summary>
public sealed class GetMonthlySummaryUseCase
{
    private readonly IFiscalYearRepository _fiscalYearRepository;
    private readonly IKardexRepository _kardexRepository;
    private readonly IContributionPauseRepository _pauseRepository;

    public GetMonthlySummaryUseCase(
        IFiscalYearRepository fiscalYearRepository,
        IKardexRepository kardexRepository,
        IContributionPauseRepository pauseRepository)
    {
        _fiscalYearRepository = fiscalYearRepository;
        _kardexRepository = kardexRepository;
        _pauseRepository = pauseRepository;
    }

    public async Task<MonthlySummaryResponse> ExecuteAsync(
        long? fiscalYearId,
        int? year,
        int? month,
        CancellationToken cancellationToken = default)
    {
        if (month.HasValue && (month.Value < 1 || month.Value > 12))
        {
            throw new DomainException(
                ErrorCatalog.Common.ValidationFailed,
                validationErrors: new Dictionary<string, string[]>
                {
                    ["month"] = ["El mes debe estar entre 1 y 12."]
                });
        }

        FiscalYear fiscalYear;
        if (fiscalYearId.HasValue)
        {
            fiscalYear = await _fiscalYearRepository.GetByIdAsync(fiscalYearId.Value, cancellationToken)
                ?? throw new DomainException(ErrorCatalog.FiscalYears.NotFound);
        }
        else
        {
            fiscalYear = await _fiscalYearRepository.GetActiveAsync(cancellationToken)
                ?? throw new DomainException(ErrorCatalog.Kardex.ActiveFiscalYearNotFound);
        }

        var movements = await _kardexRepository.GetByFiscalYearAsync(fiscalYear.Id, year, month, cancellationToken);
        var activePauses = await _pauseRepository.GetActivePausesAsync(cancellationToken);

        var months = movements
            .GroupBy(m => (m.PeriodYear, m.PeriodMonth))
            .OrderBy(g => g.Key.PeriodYear)
            .ThenBy(g => g.Key.PeriodMonth)
            .Select(g =>
            {
                var (y, mo) = g.Key;
                var contributions = g.Where(m => m.MovementType is
                    KardexMovementType.APORTE_INICIAL or
                    KardexMovementType.APORTE_MENSUAL or
                    KardexMovementType.APORTE_RECUPERACION).ToList();

                var reversals = g.Where(m => m.MovementType is
                    KardexMovementType.EXTORNO_APORTE or
                    KardexMovementType.EXTORNO_INTERES).ToList();

                var withdrawals = g.Where(m => m.MovementType is
                    KardexMovementType.RETIRO_PARCIAL or
                    KardexMovementType.RETIRO_DEFINITIVO).ToList();

                var interest = g.Where(m => m.MovementType == KardexMovementType.INTERES_TRIMESTRAL).ToList();

                var pausedCount = activePauses
                    .Where(p => p.CoversPeriod(y, mo))
                    .Select(p => p.AffiliationId)
                    .Distinct()
                    .Count();

                return new MonthlySummaryItemDto(
                    Year: y,
                    Month: mo,
                    ContributingMembersCount: contributions.Select(c => c.AffiliationId).Distinct().Count(),
                    PausedMembersCount: pausedCount,
                    TotalContributionsAmount: Money.Round(contributions.Sum(c => c.Amount)),
                    ReversalsCount: reversals.Count,
                    TotalReversalsAmount: Money.Round(reversals.Sum(r => r.Amount)),
                    TotalWithdrawalsAmount: Money.Round(withdrawals.Sum(w => w.Amount)),
                    TotalInterestAmount: Money.Round(interest.Sum(i => i.Amount)));
            })
            .ToList();

        return new MonthlySummaryResponse(fiscalYear.Id, fiscalYear.Code, months);
    }
}
