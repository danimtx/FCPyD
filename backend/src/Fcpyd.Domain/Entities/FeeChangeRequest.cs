using Fcpyd.Domain.Enums;
using Fcpyd.Domain.Errors;
using Fcpyd.Domain.Exceptions;
using Fcpyd.Domain.ValueObjects;

namespace Fcpyd.Domain.Entities;

/// <summary>
/// Solicitud de incremento o disminución de cuota mensual enviada por el socio
/// y sujeta a aprobación del Administrador (aplicada de forma diferida por el Worker).
/// </summary>
public sealed class FeeChangeRequest
{
    public Guid Id { get; private set; }
    public Guid MemberId { get; private set; }
    public FeeChangeType ChangeType { get; private set; }
    public decimal PreviousFee { get; private set; }
    public decimal RequestedFee { get; private set; }
    public int EffectiveYear { get; private set; }
    public int EffectiveMonth { get; private set; }
    public FeeChangeRequestStatus Status { get; private set; } = FeeChangeRequestStatus.PENDIENTE;
    public bool Applied { get; private set; }
    public DateTime? AppliedAtUtc { get; private set; }
    public string? AdminObservation { get; private set; }
    public Guid? ReviewedBy { get; private set; }
    public DateTime? ReviewedAtUtc { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    private FeeChangeRequest() { }

    /// <summary>
    /// Crea una solicitud en estado PENDIENTE validando cuota mínima, diferencia respecto a la actual
    /// e infiriendo automáticamente INCREMENTO o DISMINUCION.
    /// </summary>
    public static FeeChangeRequest Create(
        Guid memberId,
        decimal currentFee,
        decimal requestedFee,
        int effectiveYear,
        int effectiveMonth,
        DateTime nowUtc)
    {
        var roundedCurrent = Money.Round(currentFee);
        var roundedRequested = Money.Round(requestedFee);

        if (roundedRequested < Member.MinimumMonthlyFee)
        {
            throw new DomainException(
                ErrorCatalog.Common.ValidationFailed,
                validationErrors: new Dictionary<string, string[]>
                {
                    ["requestedFee"] = [$"La cuota mensual mínima permitida es Bs. {Member.MinimumMonthlyFee:F2}."]
                });
        }

        if (roundedRequested == roundedCurrent)
        {
            throw new DomainException(ErrorCatalog.FeeChangeRequests.RequestedFeeEqualsCurrent);
        }

        if (effectiveMonth < 1 || effectiveMonth > 12 || effectiveYear < 2000 || effectiveYear > 2100)
        {
            throw new DomainException(
                ErrorCatalog.Common.ValidationFailed,
                validationErrors: new Dictionary<string, string[]>
                {
                    ["effectiveMonth"] = ["El periodo efectivo debe tener un año válido y un mes entre 1 y 12."]
                });
        }

        var changeType = roundedRequested > roundedCurrent
            ? FeeChangeType.INCREMENTO
            : FeeChangeType.DISMINUCION;

        return new FeeChangeRequest
        {
            Id = Guid.CreateVersion7(),
            MemberId = memberId,
            ChangeType = changeType,
            PreviousFee = roundedCurrent,
            RequestedFee = roundedRequested,
            EffectiveYear = effectiveYear,
            EffectiveMonth = effectiveMonth,
            Status = FeeChangeRequestStatus.PENDIENTE,
            Applied = false,
            AppliedAtUtc = null,
            AdminObservation = null,
            ReviewedBy = null,
            ReviewedAtUtc = null,
            CreatedAtUtc = nowUtc
        };
    }

    /// <summary>Cancela la solicitud por parte del propio socio solo si sigue PENDIENTE.</summary>
    public void Cancel()
    {
        if (Status != FeeChangeRequestStatus.PENDIENTE)
        {
            throw new DomainException(ErrorCatalog.FeeChangeRequests.AlreadyProcessed);
        }

        Status = FeeChangeRequestStatus.CANCELADA;
    }

    /// <summary>
    /// Aprueba la solicitud manteniendo Applied = false para que el Worker actualice la cuota
    /// al llegar (EffectiveYear, EffectiveMonth).
    /// </summary>
    public void Approve(Guid adminUserId, string? adminObservation, DateTime nowUtc)
    {
        if (Status != FeeChangeRequestStatus.PENDIENTE)
        {
            throw new DomainException(ErrorCatalog.FeeChangeRequests.AlreadyProcessed);
        }

        Status = FeeChangeRequestStatus.APROBADA;
        Applied = false;
        AdminObservation = string.IsNullOrWhiteSpace(adminObservation) ? null : adminObservation.Trim();
        ReviewedBy = adminUserId;
        ReviewedAtUtc = nowUtc;
    }

    /// <summary>Rechaza la solicitud exigiendo observación obligatoria del Administrador.</summary>
    public void Reject(Guid adminUserId, string adminObservation, DateTime nowUtc)
    {
        if (Status != FeeChangeRequestStatus.PENDIENTE)
        {
            throw new DomainException(ErrorCatalog.FeeChangeRequests.AlreadyProcessed);
        }

        if (string.IsNullOrWhiteSpace(adminObservation) || adminObservation.Trim().Length > 300)
        {
            throw new DomainException(
                ErrorCatalog.Common.ValidationFailed,
                validationErrors: new Dictionary<string, string[]>
                {
                    ["adminObservation"] = ["El motivo de rechazo es obligatorio y no puede superar los 300 caracteres."]
                });
        }

        Status = FeeChangeRequestStatus.RECHAZADA;
        AdminObservation = adminObservation.Trim();
        ReviewedBy = adminUserId;
        ReviewedAtUtc = nowUtc;
    }
}
