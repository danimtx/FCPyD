using Fcpyd.Application.Ports.Persistence;
using Fcpyd.Domain.Entities;
using Fcpyd.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Fcpyd.Infrastructure.Persistence.Repositories;

/// <summary>Repositorio EF Core para socios con soporte de bloqueo FOR UPDATE y snapshots financieros.</summary>
public sealed class MemberRepository : IMemberRepository
{
    private readonly FcpydDbContext _dbContext;

    public MemberRepository(FcpydDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public Task<Member?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        _dbContext.Members.FirstOrDefaultAsync(m => m.Id == id, cancellationToken);

    public Task<Member?> GetByIdForUpdateAsync(Guid id, CancellationToken cancellationToken = default) =>
        _dbContext.Members
            .FromSqlInterpolated($"SELECT * FROM socios WHERE id = {id} FOR UPDATE")
            .FirstOrDefaultAsync(cancellationToken);

    public Task<Member?> GetByUserIdAsync(Guid userId, CancellationToken cancellationToken = default) =>
        _dbContext.Members.FirstOrDefaultAsync(m => m.UserId == userId, cancellationToken);

    public async Task<IReadOnlyList<Member>> GetAllAsync(CancellationToken cancellationToken = default) =>
        await _dbContext.Members.AsNoTracking().ToListAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, Member>> GetByIdsAsync(
        IEnumerable<Guid> memberIds,
        CancellationToken cancellationToken = default)
    {
        var ids = memberIds.Distinct().ToList();
        if (ids.Count == 0) return new Dictionary<Guid, Member>();

        return await _dbContext.Members
            .AsNoTracking()
            .Where(m => ids.Contains(m.Id))
            .ToDictionaryAsync(m => m.Id, cancellationToken);
    }

    public async Task<IReadOnlyDictionary<Guid, Member>> GetByUserIdsAsync(
        IEnumerable<Guid> userIds,
        CancellationToken cancellationToken = default)
    {
        var ids = userIds.Distinct().ToList();
        if (ids.Count == 0) return new Dictionary<Guid, Member>();

        return await _dbContext.Members
            .AsNoTracking()
            .Where(m => ids.Contains(m.UserId))
            .ToDictionaryAsync(m => m.UserId, cancellationToken);
    }

    public async Task<IReadOnlyList<MemberFinancialSnapshot>> GetFinancialSnapshotsAsync(
        CancellationToken cancellationToken = default)
    {
        var members = await _dbContext.Members
            .AsNoTracking()
            .Select(m => new { m.Id, m.MonthlyFee })
            .ToListAsync(cancellationToken);

        var affiliations = await _dbContext.Affiliations
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        var activePauseAffiliationIds = await _dbContext.ContributionPauses
            .AsNoTracking()
            .Where(p => p.IsActive)
            .Select(p => p.AffiliationId)
            .Distinct()
            .ToHashSetAsync(cancellationToken);

        var latestByMember = affiliations
            .GroupBy(a => a.MemberId)
            .ToDictionary(
                g => g.Key,
                g => g.OrderByDescending(a => a.AffiliationNumber).First());

        var result = new List<MemberFinancialSnapshot>(members.Count);
        foreach (var m in members)
        {
            if (!latestByMember.TryGetValue(m.Id, out var latest))
                continue;

            result.Add(new MemberFinancialSnapshot(
                MemberId: m.Id,
                MonthlyFee: m.MonthlyFee,
                JoinYear: latest.JoinYear,
                JoinMonth: latest.JoinMonth,
                AffiliationStatus: latest.Status,
                HasActiveContributionPause: latest.Status == AffiliationStatus.ACTIVA && activePauseAffiliationIds.Contains(latest.Id),
                CurrentBalance: latest.CurrentBalance));
        }

        return result;
    }

    public Task AddAsync(Member member, CancellationToken cancellationToken = default) =>
        _dbContext.Members.AddAsync(member, cancellationToken).AsTask();
}

/// <summary>Repositorio EF Core para afiliaciones con bloqueo pesimista FOR UPDATE.</summary>
public sealed class AffiliationRepository : IAffiliationRepository
{
    private readonly FcpydDbContext _dbContext;

    public AffiliationRepository(FcpydDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public Task<Affiliation?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        _dbContext.Affiliations.FirstOrDefaultAsync(a => a.Id == id, cancellationToken);

    public Task<Affiliation?> GetActiveByMemberIdAsync(Guid memberId, CancellationToken cancellationToken = default) =>
        _dbContext.Affiliations
            .FirstOrDefaultAsync(a => a.MemberId == memberId && a.Status == AffiliationStatus.ACTIVA, cancellationToken);

    public Task<Affiliation?> GetActiveByMemberIdForUpdateAsync(Guid memberId, CancellationToken cancellationToken = default) =>
        _dbContext.Affiliations
            .FromSqlInterpolated($"SELECT * FROM afiliaciones WHERE socio_id = {memberId} AND estado = 'ACTIVA' FOR UPDATE")
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<Affiliation>> GetByMemberIdAsync(Guid memberId, CancellationToken cancellationToken = default) =>
        await _dbContext.Affiliations
            .AsNoTracking()
            .Where(a => a.MemberId == memberId)
            .OrderBy(a => a.AffiliationNumber)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Affiliation>> GetByMemberIdForUpdateAsync(Guid memberId, CancellationToken cancellationToken = default) =>
        await _dbContext.Affiliations
            .FromSqlInterpolated($"SELECT * FROM afiliaciones WHERE socio_id = {memberId} ORDER BY numero_afiliacion ASC FOR UPDATE")
            .ToListAsync(cancellationToken);

    public Task AddAsync(Affiliation affiliation, CancellationToken cancellationToken = default) =>
        _dbContext.Affiliations.AddAsync(affiliation, cancellationToken).AsTask();
}

/// <summary>Repositorio EF Core para pausas de aportes automáticos.</summary>
public sealed class ContributionPauseRepository : IContributionPauseRepository
{
    private readonly FcpydDbContext _dbContext;

    public ContributionPauseRepository(FcpydDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<IReadOnlyList<ContributionPause>> GetByMemberIdAsync(Guid memberId, CancellationToken cancellationToken = default)
    {
        var affiliationIds = await _dbContext.Affiliations
            .AsNoTracking()
            .Where(a => a.MemberId == memberId)
            .Select(a => a.Id)
            .ToListAsync(cancellationToken);

        if (affiliationIds.Count == 0) return [];

        return await _dbContext.ContributionPauses
            .AsNoTracking()
            .Where(p => affiliationIds.Contains(p.AffiliationId))
            .OrderByDescending(p => p.CreatedAtUtc)
            .ToListAsync(cancellationToken);
    }

    public async Task<ContributionPause?> GetByIdAndMemberIdAsync(Guid pauseId, Guid memberId, CancellationToken cancellationToken = default)
    {
        var affiliationIds = await _dbContext.Affiliations
            .AsNoTracking()
            .Where(a => a.MemberId == memberId)
            .Select(a => a.Id)
            .ToListAsync(cancellationToken);

        return await _dbContext.ContributionPauses
            .FirstOrDefaultAsync(p => p.Id == pauseId && affiliationIds.Contains(p.AffiliationId), cancellationToken);
    }

    public async Task<IReadOnlyList<ContributionPause>> GetActivePausesAsync(CancellationToken cancellationToken = default) =>
        await _dbContext.ContributionPauses
            .AsNoTracking()
            .Where(p => p.IsActive)
            .ToListAsync(cancellationToken);

    public Task AddAsync(ContributionPause pause, CancellationToken cancellationToken = default) =>
        _dbContext.ContributionPauses.AddAsync(pause, cancellationToken).AsTask();

    public Task CancelAllActiveByAffiliationIdAsync(Guid affiliationId, Guid cancelledBy, DateTime nowUtc, CancellationToken cancellationToken = default) =>
        _dbContext.ContributionPauses
            .Where(p => p.AffiliationId == affiliationId && p.IsActive)
            .ExecuteUpdateAsync(s => s
                .SetProperty(p => p.IsActive, false)
                .SetProperty(p => p.CancelledBy, cancelledBy)
                .SetProperty(p => p.CancelledAtUtc, nowUtc),
                cancellationToken);
}

/// <summary>Repositorio EF Core para gestiones anuales.</summary>
public sealed class FiscalYearRepository : IFiscalYearRepository
{
    private readonly FcpydDbContext _dbContext;

    public FiscalYearRepository(FcpydDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public Task<FiscalYear?> GetActiveAsync(CancellationToken cancellationToken = default) =>
        _dbContext.FiscalYears
            .AsNoTracking()
            .Where(f => !f.IsClosed)
            .OrderByDescending(f => f.StartDate)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<FiscalYear?> GetByIdAsync(long id, CancellationToken cancellationToken = default) =>
        _dbContext.FiscalYears.AsNoTracking().FirstOrDefaultAsync(f => f.Id == id, cancellationToken);

    public async Task<IReadOnlyList<FiscalYear>> GetByIdsAsync(IEnumerable<long> ids, CancellationToken cancellationToken = default)
    {
        var idList = ids.Distinct().ToList();
        if (idList.Count == 0) return [];

        return await _dbContext.FiscalYears
            .AsNoTracking()
            .Where(f => idList.Contains(f.Id))
            .OrderBy(f => f.StartDate)
            .ToListAsync(cancellationToken);
    }
}

/// <summary>Repositorio EF Core INSERT-only para el Kardex inmutable.</summary>
public sealed class KardexRepository : IKardexRepository
{
    private static readonly KardexMovementType[] ContributionTypes =
    [
        KardexMovementType.APORTE_INICIAL,
        KardexMovementType.APORTE_MENSUAL,
        KardexMovementType.APORTE_RECUPERACION
    ];

    private readonly FcpydDbContext _dbContext;

    public KardexRepository(FcpydDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public Task AddAsync(KardexMovement movement, CancellationToken cancellationToken = default) =>
        _dbContext.KardexMovements.AddAsync(movement, cancellationToken).AsTask();

    public Task<bool> HasActiveContributionInPeriodAsync(
        Guid affiliationId,
        int year,
        int month,
        CancellationToken cancellationToken = default)
    {
        return _dbContext.KardexMovements
            .AsNoTracking()
            .Where(m =>
                m.AffiliationId == affiliationId &&
                m.PeriodYear == year &&
                m.PeriodMonth == month &&
                ContributionTypes.Contains(m.MovementType) &&
                !_dbContext.KardexMovements.Any(rev =>
                    rev.OriginMovementId == m.Id &&
                    rev.MovementType == KardexMovementType.EXTORNO_APORTE))
            .AnyAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<KardexMovement>> GetByAffiliationAndFiscalYearAsync(
        Guid affiliationId,
        long fiscalYearId,
        CancellationToken cancellationToken = default) =>
        await _dbContext.KardexMovements
            .AsNoTracking()
            .Where(m => m.AffiliationId == affiliationId && m.FiscalYearId == fiscalYearId)
            .OrderBy(m => m.MovementDate)
            .ThenBy(m => m.Id)
            .ToListAsync(cancellationToken);

    public async Task<decimal> GetLastBalanceBeforeFiscalYearAsync(
        Guid affiliationId,
        DateOnly fiscalYearStartDate,
        CancellationToken cancellationToken = default)
    {
        var last = await _dbContext.KardexMovements
            .AsNoTracking()
            .Where(m => m.AffiliationId == affiliationId && m.MovementDate < fiscalYearStartDate)
            .OrderByDescending(m => m.MovementDate)
            .ThenByDescending(m => m.Id)
            .Select(m => (decimal?)m.ResultingBalance)
            .FirstOrDefaultAsync(cancellationToken);

        return last ?? 0.00m;
    }

    public async Task<IReadOnlyList<KardexMovement>> GetPagedAsync(
        Guid affiliationId,
        long fiscalYearId,
        KardexMovementType? typeFilter,
        DateOnly? cursorDate,
        long? cursorId,
        int takePlusOne,
        CancellationToken cancellationToken = default)
    {
        var query = _dbContext.KardexMovements
            .AsNoTracking()
            .Where(m => m.AffiliationId == affiliationId && m.FiscalYearId == fiscalYearId);

        if (typeFilter.HasValue)
            query = query.Where(m => m.MovementType == typeFilter.Value);

        if (cursorDate.HasValue && cursorId.HasValue)
        {
            var cDate = cursorDate.Value;
            var cId = cursorId.Value;
            query = query.Where(m =>
                m.MovementDate > cDate ||
                (m.MovementDate == cDate && m.Id > cId));
        }

        return await query
            .OrderBy(m => m.MovementDate)
            .ThenBy(m => m.Id)
            .Take(takePlusOne)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<KardexMovement>> GetByFiscalYearAsync(
        long fiscalYearId,
        int? year,
        int? month,
        CancellationToken cancellationToken = default)
    {
        var query = _dbContext.KardexMovements
            .AsNoTracking()
            .Where(m => m.FiscalYearId == fiscalYearId);

        if (year.HasValue)
            query = query.Where(m => m.PeriodYear == year.Value);

        if (month.HasValue)
            query = query.Where(m => m.PeriodMonth == month.Value);

        return await query
            .OrderBy(m => m.PeriodYear)
            .ThenBy(m => m.PeriodMonth)
            .ThenBy(m => m.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<long>> GetDistinctFiscalYearIdsByAffiliationAsync(
        Guid affiliationId,
        CancellationToken cancellationToken = default) =>
        await _dbContext.KardexMovements
            .AsNoTracking()
            .Where(m => m.AffiliationId == affiliationId)
            .Select(m => m.FiscalYearId)
            .Distinct()
            .ToListAsync(cancellationToken);
}

/// <summary>Repositorio EF Core para solicitudes de cambio de cuota con bloqueo FOR UPDATE.</summary>
public sealed class FeeChangeRequestRepository : IFeeChangeRequestRepository
{
    private readonly FcpydDbContext _dbContext;

    public FeeChangeRequestRepository(FcpydDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public Task<FeeChangeRequest?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        _dbContext.FeeChangeRequests.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public Task<FeeChangeRequest?> GetByIdForUpdateAsync(Guid id, CancellationToken cancellationToken = default) =>
        _dbContext.FeeChangeRequests
            .FromSqlInterpolated($"SELECT * FROM solicitudes_cambio_cuota WHERE id = {id} FOR UPDATE")
            .FirstOrDefaultAsync(cancellationToken);

    public Task<bool> HasPendingByMemberIdAsync(Guid memberId, CancellationToken cancellationToken = default) =>
        _dbContext.FeeChangeRequests
            .AsNoTracking()
            .AnyAsync(r => r.MemberId == memberId && r.Status == FeeChangeRequestStatus.PENDIENTE, cancellationToken);

    public Task AddAsync(FeeChangeRequest request, CancellationToken cancellationToken = default) =>
        _dbContext.FeeChangeRequests.AddAsync(request, cancellationToken).AsTask();

    public async Task<IReadOnlyList<FeeChangeRequest>> GetPagedByMemberAsync(
        Guid memberId,
        DateTime? cursorCreatedAtUtc,
        Guid? cursorId,
        int takePlusOne,
        CancellationToken cancellationToken = default)
    {
        var query = _dbContext.FeeChangeRequests
            .AsNoTracking()
            .Where(r => r.MemberId == memberId);

        if (cursorCreatedAtUtc.HasValue && cursorId.HasValue)
        {
            var cDate = cursorCreatedAtUtc.Value;
            var cId = cursorId.Value;
            query = query.Where(r =>
                r.CreatedAtUtc < cDate ||
                (r.CreatedAtUtc == cDate && r.Id.CompareTo(cId) < 0));
        }

        return await query
            .OrderByDescending(r => r.CreatedAtUtc)
            .ThenByDescending(r => r.Id)
            .Take(takePlusOne)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<FeeChangeRequest>> GetPagedAdminAsync(
        FeeChangeRequestStatus? status,
        DateTime? cursorCreatedAtUtc,
        Guid? cursorId,
        int takePlusOne,
        CancellationToken cancellationToken = default)
    {
        var query = _dbContext.FeeChangeRequests.AsNoTracking().AsQueryable();

        if (status.HasValue)
            query = query.Where(r => r.Status == status.Value);

        if (cursorCreatedAtUtc.HasValue && cursorId.HasValue)
        {
            var cDate = cursorCreatedAtUtc.Value;
            var cId = cursorId.Value;
            query = query.Where(r =>
                r.CreatedAtUtc < cDate ||
                (r.CreatedAtUtc == cDate && r.Id.CompareTo(cId) < 0));
        }

        return await query
            .OrderByDescending(r => r.CreatedAtUtc)
            .ThenByDescending(r => r.Id)
            .Take(takePlusOne)
            .ToListAsync(cancellationToken);
    }
}
