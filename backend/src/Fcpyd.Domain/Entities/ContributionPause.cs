using Fcpyd.Domain.Enums;
using Fcpyd.Domain.Errors;
using Fcpyd.Domain.Exceptions;
using Fcpyd.Domain.ValueObjects;

namespace Fcpyd.Domain.Entities;

/// <summary>
/// Pausa de aportes mensuales automáticos para el Worker.
/// No desactiva la cuenta ni detiene la capitalización de intereses trimestrales.
/// </summary>
public sealed class ContributionPause
{
    public Guid Id { get; private set; }
    public Guid AffiliationId { get; private set; }
    public ContributionPauseType Type { get; private set; }
    public int? StartYear { get; private set; }
    public int? StartMonth { get; private set; }
    public List<PausePeriod>? Periods { get; private set; }
    public string Reason { get; private set; } = string.Empty;
    public bool IsActive { get; private set; } = true;
    public Guid CreatedBy { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CancelledBy { get; private set; }
    public DateTime? CancelledAtUtc { get; private set; }

    private ContributionPause() { }

    /// <summary>Crea una pausa indefinida a partir de un año y mes específicos.</summary>
    public static ContributionPause CreateFromDateIndefinite(
        Guid affiliationId,
        int startYear,
        int startMonth,
        string reason,
        Guid createdBy,
        DateTime nowUtc)
    {
        _ = PausePeriod.Create(startYear, startMonth);
        ValidateReason(reason);

        return new ContributionPause
        {
            Id = Guid.CreateVersion7(),
            AffiliationId = affiliationId,
            Type = ContributionPauseType.FROM_DATE_INDEFINITE,
            StartYear = startYear,
            StartMonth = startMonth,
            Periods = null,
            Reason = reason.Trim(),
            IsActive = true,
            CreatedBy = createdBy,
            CreatedAtUtc = nowUtc
        };
    }

    /// <summary>Crea una pausa para una lista específica de periodos año/mes.</summary>
    public static ContributionPause CreateSpecificPeriods(
        Guid affiliationId,
        IEnumerable<PausePeriod> periods,
        string reason,
        Guid createdBy,
        DateTime nowUtc)
    {
        ValidateReason(reason);
        var distinctPeriods = periods
            .Select(p => PausePeriod.Create(p.Year, p.Month))
            .Distinct()
            .OrderBy(p => p.Year)
            .ThenBy(p => p.Month)
            .ToList();

        if (distinctPeriods.Count == 0)
        {
            throw new DomainException(
                ErrorCatalog.Common.ValidationFailed,
                validationErrors: new Dictionary<string, string[]>
                {
                    ["periods"] = ["Debes especificar al menos un periodo (año y mes) para la pausa."]
                });
        }

        return new ContributionPause
        {
            Id = Guid.CreateVersion7(),
            AffiliationId = affiliationId,
            Type = ContributionPauseType.SPECIFIC_PERIODS,
            StartYear = null,
            StartMonth = null,
            Periods = distinctPeriods,
            Reason = reason.Trim(),
            IsActive = true,
            CreatedBy = createdBy,
            CreatedAtUtc = nowUtc
        };
    }

    /// <summary>Evalúa si esta pausa activa cubre el periodo (year, month).</summary>
    public bool CoversPeriod(int year, int month)
    {
        if (!IsActive) return false;

        return Type switch
        {
            ContributionPauseType.FROM_DATE_INDEFINITE when StartYear.HasValue && StartMonth.HasValue =>
                year > StartYear.Value || (year == StartYear.Value && month >= StartMonth.Value),
            ContributionPauseType.SPECIFIC_PERIODS when Periods is not null =>
                Periods.Any(p => p.Year == year && p.Month == month),
            _ => false
        };
    }

    /// <summary>Cancela la pausa para reanudar abonos desde el siguiente periodo.</summary>
    public void Cancel(Guid cancelledBy, DateTime nowUtc)
    {
        IsActive = false;
        CancelledBy = cancelledBy;
        CancelledAtUtc = nowUtc;
    }

    private static void ValidateReason(string reason)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 300)
        {
            throw new DomainException(
                ErrorCatalog.Common.ValidationFailed,
                validationErrors: new Dictionary<string, string[]>
                {
                    ["reason"] = ["El motivo es obligatorio y no puede superar los 300 caracteres."]
                });
        }
    }
}
