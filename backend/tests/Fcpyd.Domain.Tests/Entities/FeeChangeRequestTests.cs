using Fcpyd.Domain.Entities;
using Fcpyd.Domain.Enums;
using Fcpyd.Domain.Errors;
using Fcpyd.Domain.Exceptions;

namespace Fcpyd.Domain.Tests.Entities;

/// <summary>
/// Pruebas unitarias de dominio para FeeChangeRequest (inferencia INCREMENTO/DISMINUCION,
/// rechazo igual a actual o < 100, cancelación, aprobación con applied=false y rechazo con motivo).
/// </summary>
public sealed class FeeChangeRequestTests
{
    [Fact]
    public void Create_ShouldInferIncrementAndDecrementAndRejectEqualOrBelowMinimum()
    {
        var memberId = Guid.CreateVersion7();
        var now = DateTime.UtcNow;

        var inc = FeeChangeRequest.Create(memberId, 100.00m, 300.00m, 2026, 8, now);
        Assert.Equal(FeeChangeType.INCREMENTO, inc.ChangeType);
        Assert.Equal(FeeChangeRequestStatus.PENDIENTE, inc.Status);
        Assert.False(inc.Applied);

        var dec = FeeChangeRequest.Create(memberId, 300.00m, 150.00m, 2026, 8, now);
        Assert.Equal(FeeChangeType.DISMINUCION, dec.ChangeType);

        var eqEx = Assert.Throws<DomainException>(() => FeeChangeRequest.Create(memberId, 200.00m, 200.00m, 2026, 8, now));
        Assert.Equal(ErrorCatalog.FeeChangeRequests.RequestedFeeEqualsCurrent, eqEx.Error);

        var minEx = Assert.Throws<DomainException>(() => FeeChangeRequest.Create(memberId, 200.00m, 99.99m, 2026, 8, now));
        Assert.Equal(ErrorCatalog.Common.ValidationFailed, minEx.Error);
    }

    [Fact]
    public void Lifecycle_ShouldEnforcePendingOnlyTransitionsAndMandatoryRejectObservation()
    {
        var now = DateTime.UtcNow;
        var req = FeeChangeRequest.Create(Guid.CreateVersion7(), 100.00m, 250.00m, 2026, 8, now);

        // Rechazar sin observación -> 400 VALIDACION_FALLIDA
        var noObsEx = Assert.Throws<DomainException>(() => req.Reject(Guid.CreateVersion7(), "   ", now));
        Assert.Equal(ErrorCatalog.Common.ValidationFailed, noObsEx.Error);

        // Aprobar -> APROBADA con Applied = false
        req.Approve(Guid.CreateVersion7(), "Formulario verificado", now);
        Assert.Equal(FeeChangeRequestStatus.APROBADA, req.Status);
        Assert.False(req.Applied);

        // Cancelar tras aprobación -> 409 SOLICITUD_CUOTA_YA_PROCESADA
        var processedEx = Assert.Throws<DomainException>(() => req.Cancel());
        Assert.Equal(ErrorCatalog.FeeChangeRequests.AlreadyProcessed, processedEx.Error);
    }
}
