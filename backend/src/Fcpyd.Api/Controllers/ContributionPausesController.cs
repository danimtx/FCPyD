using Fcpyd.Application.DTOs.Auth;
using Fcpyd.Application.DTOs.Members;
using Fcpyd.Application.UseCases.Members;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Fcpyd.Api.Controllers;

/// <summary>
/// Controlador de pausas de aportes automáticos para el Worker (/api/v1/members/{id}/contribution-pauses).
/// </summary>
[ApiController]
[Route("api/v1/members/{id:guid}/contribution-pauses")]
public sealed class ContributionPausesController : ControllerBase
{
    private readonly ListContributionPausesUseCase _listUseCase;
    private readonly CreateContributionPauseUseCase _createUseCase;
    private readonly CancelContributionPauseUseCase _cancelUseCase;

    public ContributionPausesController(
        ListContributionPausesUseCase listUseCase,
        CreateContributionPauseUseCase createUseCase,
        CancelContributionPauseUseCase cancelUseCase)
    {
        _listUseCase = listUseCase;
        _createUseCase = createUseCase;
        _cancelUseCase = cancelUseCase;
    }

    /// <summary>Lista el historial de pausas activas e inactivas del socio.</summary>
    [HttpGet]
    [Authorize(Roles = "ADMINISTRADOR,OPERADOR")]
    public async Task<ActionResult<MemberContributionPausesResponse>> List(
        Guid id,
        CancellationToken cancellationToken)
        => Ok(await _listUseCase.ExecuteAsync(id, cancellationToken));

    /// <summary>Registra una pausa FROM_DATE_INDEFINITE o SPECIFIC_PERIODS (solo ADMINISTRADOR).</summary>
    [HttpPost]
    [Authorize(Roles = "ADMINISTRADOR")]
    public async Task<ActionResult<ContributionPauseItemDto>> Create(
        Guid id,
        [FromBody] CreateContributionPauseRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _createUseCase.ExecuteAsync(id, request, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, result);
    }

    /// <summary>Cancela/desactiva una pausa de aportes automáticos (solo ADMINISTRADOR).</summary>
    [HttpDelete("{pauseId:guid}")]
    [Authorize(Roles = "ADMINISTRADOR")]
    public async Task<ActionResult<MessageResponse>> Cancel(
        Guid id,
        Guid pauseId,
        CancellationToken cancellationToken)
        => Ok(await _cancelUseCase.ExecuteAsync(id, pauseId, cancellationToken));
}
