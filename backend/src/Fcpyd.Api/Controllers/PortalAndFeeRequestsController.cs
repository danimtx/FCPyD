using Fcpyd.Application.Common.Pagination;
using Fcpyd.Application.DTOs.Auth;
using Fcpyd.Application.DTOs.Kardex;
using Fcpyd.Application.DTOs.Portal;
using Fcpyd.Application.UseCases.FeeChangeRequests;
using Fcpyd.Application.UseCases.Portal;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Fcpyd.Api.Controllers;

/// <summary>
/// Controlador del Portal del Socio (/api/v1/portal, rol SOCIO).
/// Todos los endpoints derivan la identidad exclusivamente del JWT y operan sobre la afiliación activa.
/// </summary>
[ApiController]
[Route("api/v1/portal")]
[Authorize(Roles = "SOCIO")]
public sealed class PortalController : ControllerBase
{
    private readonly GetPortalMeUseCase _getMeUseCase;
    private readonly GetPortalFiscalYearsUseCase _getFiscalYearsUseCase;
    private readonly GetPortalKardexUseCase _getKardexUseCase;
    private readonly ListPortalFeeChangeRequestsUseCase _listFeeRequestsUseCase;
    private readonly CreateFeeChangeRequestUseCase _createFeeRequestUseCase;
    private readonly CancelFeeChangeRequestUseCase _cancelFeeRequestUseCase;

    public PortalController(
        GetPortalMeUseCase getMeUseCase,
        GetPortalFiscalYearsUseCase getFiscalYearsUseCase,
        GetPortalKardexUseCase getKardexUseCase,
        ListPortalFeeChangeRequestsUseCase listFeeRequestsUseCase,
        CreateFeeChangeRequestUseCase createFeeRequestUseCase,
        CancelFeeChangeRequestUseCase cancelFeeRequestUseCase)
    {
        _getMeUseCase = getMeUseCase;
        _getFiscalYearsUseCase = getFiscalYearsUseCase;
        _getKardexUseCase = getKardexUseCase;
        _listFeeRequestsUseCase = listFeeRequestsUseCase;
        _createFeeRequestUseCase = createFeeRequestUseCase;
        _cancelFeeRequestUseCase = cancelFeeRequestUseCase;
    }

    /// <summary>Devuelve el perfil del socio, teléfono opcional, cuota y resumen financiero actual.</summary>
    [HttpGet("me")]
    public async Task<ActionResult<PortalMeResponse>> GetMe(CancellationToken cancellationToken)
        => Ok(await _getMeUseCase.ExecuteAsync(cancellationToken));

    /// <summary>Lista las gestiones en las que participa la afiliación activa del socio.</summary>
    [HttpGet("fiscal-years")]
    public async Task<ActionResult<PortalFiscalYearsResponse>> GetFiscalYears(CancellationToken cancellationToken)
        => Ok(await _getFiscalYearsUseCase.ExecuteAsync(cancellationToken));

    /// <summary>Consulta el Kardex inmutable del socio en su afiliación activa paginado por token.</summary>
    [HttpGet("kardex")]
    public async Task<ActionResult<MemberKardexResponse>> GetKardex(
        [FromQuery] long? fiscalYearId,
        [FromQuery] int? pageSize,
        [FromQuery] string? pageToken,
        CancellationToken cancellationToken)
        => Ok(await _getKardexUseCase.ExecuteAsync(fiscalYearId, pageSize, pageToken, cancellationToken));

    /// <summary>Lista el historial de solicitudes de cambio de cuota del socio paginado por token.</summary>
    [HttpGet("fee-change-requests")]
    public async Task<ActionResult<CursorPagedResponse<PortalFeeChangeRequestItemDto>>> ListFeeChangeRequests(
        [FromQuery] int? pageSize,
        [FromQuery] string? pageToken,
        CancellationToken cancellationToken)
        => Ok(await _listFeeRequestsUseCase.ExecuteAsync(pageSize, pageToken, cancellationToken));

    /// <summary>Crea una nueva solicitud de incremento o disminución de cuota mensual.</summary>
    [HttpPost("fee-change-requests")]
    public async Task<ActionResult<PortalFeeChangeRequestItemDto>> CreateFeeChangeRequest(
        [FromBody] CreateFeeChangeRequestDto request,
        CancellationToken cancellationToken)
    {
        var result = await _createFeeRequestUseCase.ExecuteAsync(request, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, result);
    }

    /// <summary>Cancela una solicitud propia de cambio de cuota si aún sigue PENDIENTE.</summary>
    [HttpDelete("fee-change-requests/{requestId:guid}")]
    public async Task<ActionResult<MessageResponse>> CancelFeeChangeRequest(
        Guid requestId,
        CancellationToken cancellationToken)
        => Ok(await _cancelFeeRequestUseCase.ExecuteAsync(requestId, cancellationToken));
}

/// <summary>
/// Controlador de auditoría de reseteos de contraseña (solo lectura, ADMINISTRADOR).
/// </summary>
[ApiController]
[Route("api/v1/audit")]
[Authorize(Roles = "ADMINISTRADOR")]
public sealed class AuditController : ControllerBase
{
    private readonly ListPasswordResetAuditsUseCase _listAuditsUseCase;

    public AuditController(ListPasswordResetAuditsUseCase listAuditsUseCase)
    {
        _listAuditsUseCase = listAuditsUseCase;
    }

    /// <summary>Lista el historial paginado por token de recuperaciones de contraseña.</summary>
    [HttpGet("password-resets")]
    public async Task<ActionResult<CursorPagedResponse<PasswordResetAuditItemDto>>> ListPasswordResets(
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        [FromQuery] bool? completed,
        [FromQuery] int? pageSize,
        [FromQuery] string? pageToken,
        CancellationToken cancellationToken)
        => Ok(await _listAuditsUseCase.ExecuteAsync(from, to, completed, pageSize, pageToken, cancellationToken));
}

/// <summary>
/// Controlador administrativo de bandeja, aprobación y rechazo de solicitudes de cambio de cuota.
/// </summary>
[ApiController]
[Route("api/v1/fee-change-requests")]
public sealed class FeeChangeRequestsController : ControllerBase
{
    private readonly ListAdminFeeChangeRequestsUseCase _listUseCase;
    private readonly ApproveFeeChangeRequestUseCase _approveUseCase;
    private readonly RejectFeeChangeRequestUseCase _rejectUseCase;

    public FeeChangeRequestsController(
        ListAdminFeeChangeRequestsUseCase listUseCase,
        ApproveFeeChangeRequestUseCase approveUseCase,
        RejectFeeChangeRequestUseCase rejectUseCase)
    {
        _listUseCase = listUseCase;
        _approveUseCase = approveUseCase;
        _rejectUseCase = rejectUseCase;
    }

    /// <summary>Lista la bandeja paginada por token de solicitudes de cambio de cuota.</summary>
    [HttpGet]
    [Authorize(Roles = "ADMINISTRADOR,OPERADOR")]
    public async Task<ActionResult<CursorPagedResponse<AdminFeeChangeRequestItemDto>>> List(
        [FromQuery] string? status,
        [FromQuery] int? pageSize,
        [FromQuery] string? pageToken,
        CancellationToken cancellationToken)
        => Ok(await _listUseCase.ExecuteAsync(status, pageSize, pageToken, cancellationToken));

    /// <summary>Aprueba una solicitud pendiente (aplicada = false para ejecución diferida del Worker).</summary>
    [HttpPost("{requestId:guid}/approve")]
    [Authorize(Roles = "ADMINISTRADOR")]
    public async Task<ActionResult<PortalFeeChangeRequestItemDto>> Approve(
        Guid requestId,
        [FromBody] ApproveFeeChangeRequestDto? request,
        CancellationToken cancellationToken)
        => Ok(await _approveUseCase.ExecuteAsync(requestId, request, cancellationToken));

    /// <summary>Rechaza una solicitud pendiente exigiendo motivo obligatorio.</summary>
    [HttpPost("{requestId:guid}/reject")]
    [Authorize(Roles = "ADMINISTRADOR")]
    public async Task<ActionResult<PortalFeeChangeRequestItemDto>> Reject(
        Guid requestId,
        [FromBody] RejectFeeChangeRequestDto request,
        CancellationToken cancellationToken)
        => Ok(await _rejectUseCase.ExecuteAsync(requestId, request, cancellationToken));
}
