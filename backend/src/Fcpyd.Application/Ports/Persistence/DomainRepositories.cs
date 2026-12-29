using Fcpyd.Domain.Entities;
using Fcpyd.Domain.Enums;

namespace Fcpyd.Application.Ports.Persistence;

/// <summary>Proyección liviana y fresca desde BD de los campos financieros/estado de cada socio.</summary>
public sealed record MemberFinancialSnapshot(
    Guid MemberId,
    decimal MonthlyFee,
    int JoinYear,
    int JoinMonth,
    AffiliationStatus AffiliationStatus,
    bool HasActiveContributionPause,
    decimal CurrentBalance);

/// <summary>Repositorio de persistencia para socios.</summary>
public interface IMemberRepository
{
    Task<Member?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<Member?> GetByIdForUpdateAsync(Guid id, CancellationToken cancellationToken = default);
    Task<Member?> GetByUserIdAsync(Guid userId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Member>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyDictionary<Guid, Member>> GetByIdsAsync(IEnumerable<Guid> memberIds, CancellationToken cancellationToken = default);
    Task<IReadOnlyDictionary<Guid, Member>> GetByUserIdsAsync(IEnumerable<Guid> userIds, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MemberFinancialSnapshot>> GetFinancialSnapshotsAsync(CancellationToken cancellationToken = default);
    Task AddAsync(Member member, CancellationToken cancellationToken = default);
}

/// <summary>Repositorio de persistencia para afiliaciones con soporte de bloqueo pesimista FOR UPDATE.</summary>
public interface IAffiliationRepository
{
    Task<Affiliation?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<Affiliation?> GetActiveByMemberIdAsync(Guid memberId, CancellationToken cancellationToken = default);
    /// <summary>Obtiene la afiliación activa con bloqueo pesimista SELECT ... FOR UPDATE dentro de una transacción ACID.</summary>
    Task<Affiliation?> GetActiveByMemberIdForUpdateAsync(Guid memberId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Affiliation>> GetByMemberIdAsync(Guid memberId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Affiliation>> GetByMemberIdForUpdateAsync(Guid memberId, CancellationToken cancellationToken = default);
    Task AddAsync(Affiliation affiliation, CancellationToken cancellationToken = default);
}

/// <summary>Repositorio de persistencia para pausas de aportes automáticos.</summary>
public interface IContributionPauseRepository
{
    Task<IReadOnlyList<ContributionPause>> GetByMemberIdAsync(Guid memberId, CancellationToken cancellationToken = default);
    Task<ContributionPause?> GetByIdAndMemberIdAsync(Guid pauseId, Guid memberId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ContributionPause>> GetActivePausesAsync(CancellationToken cancellationToken = default);
    Task AddAsync(ContributionPause pause, CancellationToken cancellationToken = default);
    Task CancelAllActiveByAffiliationIdAsync(Guid affiliationId, Guid cancelledBy, DateTime nowUtc, CancellationToken cancellationToken = default);
}

/// <summary>Repositorio de persistencia para gestiones anuales.</summary>
public interface IFiscalYearRepository
{
    Task<FiscalYear?> GetActiveAsync(CancellationToken cancellationToken = default);
    Task<FiscalYear?> GetByIdAsync(long id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<FiscalYear>> GetByIdsAsync(IEnumerable<long> ids, CancellationToken cancellationToken = default);
}

/// <summary>Repositorio de lectura/escritura INSERT-only para el Kardex inmutable.</summary>
public interface IKardexRepository
{
    Task AddAsync(KardexMovement movement, CancellationToken cancellationToken = default);

    /// <summary>Verifica si existe un aporte vigente (no extornado) para la afiliación en (year, month).</summary>
    Task<bool> HasActiveContributionInPeriodAsync(Guid affiliationId, int year, int month, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<KardexMovement>> GetByAffiliationAndFiscalYearAsync(
        Guid affiliationId,
        long fiscalYearId,
        CancellationToken cancellationToken = default);

    Task<decimal> GetLastBalanceBeforeFiscalYearAsync(
        Guid affiliationId,
        DateOnly fiscalYearStartDate,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<KardexMovement>> GetPagedAsync(
        Guid affiliationId,
        long fiscalYearId,
        KardexMovementType? typeFilter,
        DateOnly? cursorDate,
        long? cursorId,
        int takePlusOne,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<KardexMovement>> GetByFiscalYearAsync(
        long fiscalYearId,
        int? year,
        int? month,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<long>> GetDistinctFiscalYearIdsByAffiliationAsync(
        Guid affiliationId,
        CancellationToken cancellationToken = default);
}

/// <summary>Repositorio de persistencia para solicitudes de cambio de cuota.</summary>
public interface IFeeChangeRequestRepository
{
    Task<FeeChangeRequest?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<FeeChangeRequest?> GetByIdForUpdateAsync(Guid id, CancellationToken cancellationToken = default);
    Task<bool> HasPendingByMemberIdAsync(Guid memberId, CancellationToken cancellationToken = default);
    Task AddAsync(FeeChangeRequest request, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<FeeChangeRequest>> GetPagedByMemberAsync(
        Guid memberId,
        DateTime? cursorCreatedAtUtc,
        Guid? cursorId,
        int takePlusOne,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<FeeChangeRequest>> GetPagedAdminAsync(
        FeeChangeRequestStatus? status,
        DateTime? cursorCreatedAtUtc,
        Guid? cursorId,
        int takePlusOne,
        CancellationToken cancellationToken = default);
}
