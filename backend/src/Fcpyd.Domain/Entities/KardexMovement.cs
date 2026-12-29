using Fcpyd.Domain.Enums;
using Fcpyd.Domain.ValueObjects;

namespace Fcpyd.Domain.Entities;

/// <summary>
/// Asiento contable 100% inmutable (INSERT-only) del Kardex de una afiliación.
/// </summary>
public sealed class KardexMovement
{
    public long Id { get; private set; }
    public Guid AffiliationId { get; private set; }
    public long FiscalYearId { get; private set; }
    public DateOnly MovementDate { get; private set; }
    public int PeriodYear { get; private set; }
    public int PeriodMonth { get; private set; }
    public KardexMovementType MovementType { get; private set; }
    public decimal Amount { get; private set; }
    public decimal PreviousBalance { get; private set; }
    public decimal ResultingBalance { get; private set; }
    public decimal? AppliedRate { get; private set; }
    public long? OriginMovementId { get; private set; }
    public string? Observation { get; private set; }
    public Guid? CreatedBy { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    private KardexMovement() { }

    /// <summary>Crea un nuevo asiento inmutable redondeando todos los montos a 2 decimales.</summary>
    public static KardexMovement Create(
        Guid affiliationId,
        long fiscalYearId,
        DateOnly movementDate,
        int periodYear,
        int periodMonth,
        KardexMovementType movementType,
        decimal amount,
        decimal previousBalance,
        decimal resultingBalance,
        decimal? appliedRate,
        long? originMovementId,
        string? observation,
        Guid? createdBy,
        DateTime nowUtc)
    {
        return new KardexMovement
        {
            AffiliationId = affiliationId,
            FiscalYearId = fiscalYearId,
            MovementDate = movementDate,
            PeriodYear = periodYear,
            PeriodMonth = periodMonth,
            MovementType = movementType,
            Amount = Money.Round(amount),
            PreviousBalance = Money.Round(previousBalance),
            ResultingBalance = Money.Round(resultingBalance),
            AppliedRate = appliedRate,
            OriginMovementId = originMovementId,
            Observation = string.IsNullOrWhiteSpace(observation) ? null : observation.Trim(),
            CreatedBy = createdBy,
            CreatedAtUtc = nowUtc
        };
    }
}
