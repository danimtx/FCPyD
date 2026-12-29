using Fcpyd.Application.Common.Pagination;
using Fcpyd.Application.DTOs.Members;
using Fcpyd.Application.UseCases.Members;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Fcpyd.Api.Controllers;

/// <summary>
/// Controlador del Módulo 1: padrón de socios, alta, edición, afiliaciones y reingresos.
/// </summary>
[ApiController]
[Route("api/v1/members")]
[Authorize(Roles = "ADMINISTRADOR,OPERADOR")]
public sealed class MembersController : ControllerBase
{
    private readonly ListMembersUseCase _listMembersUseCase;
    private readonly GetMemberByIdUseCase _getMemberByIdUseCase;
    private readonly GetMemberAffiliationsUseCase _getMemberAffiliationsUseCase;
    private readonly CreateMemberUseCase _createMemberUseCase;
    private readonly UpdateMemberUseCase _updateMemberUseCase;
    private readonly RejoinMemberUseCase _rejoinMemberUseCase;

    public MembersController(
        ListMembersUseCase listMembersUseCase,
        GetMemberByIdUseCase getMemberByIdUseCase,
        GetMemberAffiliationsUseCase getMemberAffiliationsUseCase,
        CreateMemberUseCase createMemberUseCase,
        UpdateMemberUseCase updateMemberUseCase,
        RejoinMemberUseCase rejoinMemberUseCase)
    {
        _listMembersUseCase = listMembersUseCase;
        _getMemberByIdUseCase = getMemberByIdUseCase;
        _getMemberAffiliationsUseCase = getMemberAffiliationsUseCase;
        _createMemberUseCase = createMemberUseCase;
        _updateMemberUseCase = updateMemberUseCase;
        _rejoinMemberUseCase = rejoinMemberUseCase;
    }

    /// <summary>Listado del padrón paginado por token con búsqueda instantánea insensible a mayúsculas/acentos.</summary>
    [HttpGet]
    public async Task<ActionResult<CursorPagedResponse<MemberListItemDto>>> List(
        [FromQuery] string? q,
        [FromQuery] string? status,
        [FromQuery] int? pageSize,
        [FromQuery] string? pageToken,
        CancellationToken cancellationToken)
        => Ok(await _listMembersUseCase.ExecuteAsync(q, status, pageSize, pageToken, cancellationToken));

    /// <summary>Ficha completa del socio con PII descifrada, afiliación activa y resumen financiero.</summary>
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<MemberDetailDto>> GetById(
        Guid id,
        CancellationToken cancellationToken)
        => Ok(await _getMemberByIdUseCase.ExecuteAsync(id, cancellationToken));

    /// <summary>Historial de ciclos de afiliación del socio e indicador de recuperabilidad.</summary>
    [HttpGet("{id:guid}/affiliations")]
    public async Task<ActionResult<MemberAffiliationsResponse>> GetAffiliations(
        Guid id,
        CancellationToken cancellationToken)
        => Ok(await _getMemberAffiliationsUseCase.ExecuteAsync(id, cancellationToken));

    /// <summary>Alta atómica de un socio nuevo con aporte inicial inmediato en el Kardex.</summary>
    [HttpPost]
    public async Task<ActionResult<CreateMemberResponse>> Create(
        [FromBody] CreateMemberRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _createMemberUseCase.ExecuteAsync(request, cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = result.Id }, result);
    }

    /// <summary>Edición de ficha personal (solo ADMINISTRADOR puede cambiar ci, complement o email).</summary>
    [HttpPut("{id:guid}")]
    public async Task<ActionResult<UpdateMemberResponse>> Update(
        Guid id,
        [FromBody] UpdateMemberRequest request,
        CancellationToken cancellationToken)
        => Ok(await _updateMemberUseCase.ExecuteAsync(id, request, cancellationToken));

    /// <summary>Reingreso de socio retirado en modo RECOVERY (>= 50%) o NEW_AFFILIATION.</summary>
    [HttpPost("{id:guid}/rejoin")]
    public async Task<ActionResult<RejoinMemberResponse>> Rejoin(
        Guid id,
        [FromBody] RejoinMemberRequest request,
        CancellationToken cancellationToken)
        => Ok(await _rejoinMemberUseCase.ExecuteAsync(id, request, cancellationToken));
}
