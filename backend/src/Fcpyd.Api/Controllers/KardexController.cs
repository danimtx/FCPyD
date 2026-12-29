using Fcpyd.Application.DTOs.Kardex;
using Fcpyd.Application.UseCases.Kardex;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Fcpyd.Api.Controllers;

/// <summary>
/// Controlador del Módulo 2: consultas de Kardex inmutable, resumen mensual RRHH
/// y operaciones financieras (aporte manual, retiro parcial, retiro definitivo).
/// </summary>
[ApiController]
[Route("api/v1")]
public sealed class KardexController : ControllerBase
{
    private readonly GetMemberKardexUseCase _getMemberKardexUseCase;
    private readonly GetMonthlySummaryUseCase _getMonthlySummaryUseCase;
    private readonly RegisterManualContributionUseCase _registerManualContributionUseCase;
    private readonly RegisterPartialWithdrawalUseCase _registerPartialWithdrawalUseCase;
    private readonly RegisterFinalWithdrawalUseCase _registerFinalWithdrawalUseCase;

    public KardexController(
        GetMemberKardexUseCase getMemberKardexUseCase,
        GetMonthlySummaryUseCase getMonthlySummaryUseCase,
        RegisterManualContributionUseCase registerManualContributionUseCase,
        RegisterPartialWithdrawalUseCase registerPartialWithdrawalUseCase,
        RegisterFinalWithdrawalUseCase registerFinalWithdrawalUseCase)
    {
        _getMemberKardexUseCase = getMemberKardexUseCase;
        _getMonthlySummaryUseCase = getMonthlySummaryUseCase;
        _registerManualContributionUseCase = registerManualContributionUseCase;
        _registerPartialWithdrawalUseCase = registerPartialWithdrawalUseCase;
        _registerFinalWithdrawalUseCase = registerFinalWithdrawalUseCase;
    }

    /// <summary>Consulta el Kardex inmutable de un socio paginado por token.</summary>
    [HttpGet("members/{memberId:guid}/kardex")]
    [Authorize(Roles = "ADMINISTRADOR,OPERADOR")]
    public async Task<ActionResult<MemberKardexResponse>> GetMemberKardex(
        Guid memberId,
        [FromQuery] long? fiscalYearId,
        [FromQuery] Guid? affiliationId,
        [FromQuery] string? type,
        [FromQuery] int? pageSize,
        [FromQuery] string? pageToken,
        CancellationToken cancellationToken)
        => Ok(await _getMemberKardexUseCase.ExecuteAsync(memberId, fiscalYearId, affiliationId, type, pageSize, pageToken, cancellationToken));

    /// <summary>Resumen mensual consolidado del fondo para conciliación RRHH.</summary>
    [HttpGet("kardex/monthly-summary")]
    [Authorize(Roles = "ADMINISTRADOR,OPERADOR")]
    public async Task<ActionResult<MonthlySummaryResponse>> GetMonthlySummary(
        [FromQuery] long? fiscalYearId,
        [FromQuery] int? year,
        [FromQuery] int? month,
        CancellationToken cancellationToken)
        => Ok(await _getMonthlySummaryUseCase.ExecuteAsync(fiscalYearId, year, month, cancellationToken));

    /// <summary>Registra un aporte manual excepcional insertando APORTE_MENSUAL en el Kardex.</summary>
    [HttpPost("members/{memberId:guid}/contributions")]
    [Authorize(Roles = "ADMINISTRADOR,OPERADOR")]
    public async Task<ActionResult<KardexOperationResponse>> RegisterManualContribution(
        Guid memberId,
        [FromBody] RegisterManualContributionRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _registerManualContributionUseCase.ExecuteAsync(memberId, request, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, result);
    }

    /// <summary>Registra un retiro parcial (&lt; saldo actual) en el Kardex (solo ADMINISTRADOR).</summary>
    [HttpPost("members/{memberId:guid}/withdrawals/partial")]
    [Authorize(Roles = "ADMINISTRADOR")]
    public async Task<ActionResult<KardexOperationResponse>> RegisterPartialWithdrawal(
        Guid memberId,
        [FromBody] PartialWithdrawalRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _registerPartialWithdrawalUseCase.ExecuteAsync(memberId, request, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, result);
    }

    /// <summary>Procesa el retiro definitivo (100% del saldo) desactivando usuario, tokens y pausas (solo ADMINISTRADOR).</summary>
    [HttpPost("members/{memberId:guid}/withdrawals/final")]
    [Authorize(Roles = "ADMINISTRADOR")]
    public async Task<ActionResult<FinalWithdrawalResponse>> RegisterFinalWithdrawal(
        Guid memberId,
        [FromBody] FinalWithdrawalRequest request,
        CancellationToken cancellationToken)
        => Ok(await _registerFinalWithdrawalUseCase.ExecuteAsync(memberId, request, cancellationToken));
}
