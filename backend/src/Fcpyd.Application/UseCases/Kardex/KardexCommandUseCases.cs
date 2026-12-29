using Fcpyd.Application.DTOs.Kardex;
using Fcpyd.Application.Ports.Persistence;
using Fcpyd.Application.Ports.Services;
using Fcpyd.Domain.Entities;
using Fcpyd.Domain.Enums;
using Fcpyd.Domain.Errors;
using Fcpyd.Domain.Exceptions;
using Fcpyd.Domain.ValueObjects;

namespace Fcpyd.Application.UseCases.Kardex;

/// <summary>
/// Registra un aporte mensual manual excepcional con bloqueo FOR UPDATE,
/// validación de no duplicidad en el periodo y actualización de carencia (1..3).
/// </summary>
public sealed class RegisterManualContributionUseCase
{
    private readonly IMemberRepository _memberRepository;
    private readonly IAffiliationRepository _affiliationRepository;
    private readonly IFiscalYearRepository _fiscalYearRepository;
    private readonly IKardexRepository _kardexRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUserService _currentUser;
    private readonly IDateTimeProvider _clock;

    public RegisterManualContributionUseCase(
        IMemberRepository memberRepository,
        IAffiliationRepository affiliationRepository,
        IFiscalYearRepository fiscalYearRepository,
        IKardexRepository kardexRepository,
        IUnitOfWork unitOfWork,
        ICurrentUserService currentUser,
        IDateTimeProvider clock)
    {
        _memberRepository = memberRepository;
        _affiliationRepository = affiliationRepository;
        _fiscalYearRepository = fiscalYearRepository;
        _kardexRepository = kardexRepository;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task<KardexOperationResponse> ExecuteAsync(
        Guid memberId,
        RegisterManualContributionRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.PeriodMonth < 1 || request.PeriodMonth > 12 || request.PeriodYear < 2000 || request.PeriodYear > 2100)
        {
            throw new DomainException(
                ErrorCatalog.Common.ValidationFailed,
                validationErrors: new Dictionary<string, string[]>
                {
                    ["periodMonth"] = ["El periodo indicado debe tener un año válido y un mes entre 1 y 12."]
                });
        }

        var fiscalYear = await _fiscalYearRepository.GetActiveAsync(cancellationToken)
            ?? throw new DomainException(ErrorCatalog.Kardex.ActiveFiscalYearNotFound);

        if (fiscalYear.IsClosed)
            throw new DomainException(ErrorCatalog.FiscalYears.Closed);

        if (!fiscalYear.ContainsPeriod(request.PeriodYear, request.PeriodMonth))
        {
            throw new DomainException(
                ErrorCatalog.Common.ValidationFailed,
                validationErrors: new Dictionary<string, string[]>
                {
                    ["periodMonth"] = [$"El periodo {request.PeriodYear}-{request.PeriodMonth:D2} no pertenece a la gestión activa ({fiscalYear.Code})."]
                });
        }

        var nowUtc = _clock.UtcNow;
        var movementDate = request.MovementDate ?? _clock.LaPazToday;
        var actorId = _currentUser.UserId;

        return await _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var member = await _memberRepository.GetByIdAsync(memberId, ct)
                ?? throw new DomainException(ErrorCatalog.Members.NotFound);

            var affiliation = await _affiliationRepository.GetActiveByMemberIdForUpdateAsync(member.Id, ct)
                ?? throw new DomainException(ErrorCatalog.Members.NoActiveAffiliation);

            if (await _kardexRepository.HasActiveContributionInPeriodAsync(affiliation.Id, request.PeriodYear, request.PeriodMonth, ct))
                throw new DomainException(ErrorCatalog.Kardex.DuplicatePeriodContribution);

            var amount = Money.Round(request.Amount ?? member.MonthlyFee);
            var (prevBalance, resultBalance) = affiliation.ApplyManualContribution(amount);

            var movement = KardexMovement.Create(
                affiliationId: affiliation.Id,
                fiscalYearId: fiscalYear.Id,
                movementDate: movementDate,
                periodYear: request.PeriodYear,
                periodMonth: request.PeriodMonth,
                movementType: KardexMovementType.APORTE_MENSUAL,
                amount: amount,
                previousBalance: prevBalance,
                resultingBalance: resultBalance,
                appliedRate: null,
                originMovementId: null,
                observation: string.IsNullOrWhiteSpace(request.Observation)
                    ? $"Aporte manual - {request.PeriodYear}-{request.PeriodMonth:D2}"
                    : request.Observation,
                createdBy: actorId,
                nowUtc: nowUtc);

            await _kardexRepository.AddAsync(movement, ct);
            await _unitOfWork.SaveChangesAsync(ct);

            return new KardexOperationResponse(
                MovementId: movement.Id,
                MemberId: member.Id,
                AffiliationId: affiliation.Id,
                MovementType: movement.MovementType.ToString(),
                Amount: movement.Amount,
                PreviousBalance: movement.PreviousBalance,
                ResultingBalance: movement.ResultingBalance,
                CreatedAt: movement.CreatedAtUtc);
        }, cancellationToken);
    }
}

/// <summary>
/// Registra un retiro parcial (estrictamente menor al saldo actual) con bloqueo FOR UPDATE,
/// manteniendo la afiliación ACTIVA.
/// </summary>
public sealed class RegisterPartialWithdrawalUseCase
{
    private readonly IMemberRepository _memberRepository;
    private readonly IAffiliationRepository _affiliationRepository;
    private readonly IFiscalYearRepository _fiscalYearRepository;
    private readonly IKardexRepository _kardexRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUserService _currentUser;
    private readonly IDateTimeProvider _clock;

    public RegisterPartialWithdrawalUseCase(
        IMemberRepository memberRepository,
        IAffiliationRepository affiliationRepository,
        IFiscalYearRepository fiscalYearRepository,
        IKardexRepository kardexRepository,
        IUnitOfWork unitOfWork,
        ICurrentUserService currentUser,
        IDateTimeProvider clock)
    {
        _memberRepository = memberRepository;
        _affiliationRepository = affiliationRepository;
        _fiscalYearRepository = fiscalYearRepository;
        _kardexRepository = kardexRepository;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task<KardexOperationResponse> ExecuteAsync(
        Guid memberId,
        PartialWithdrawalRequest request,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Observation) || request.Observation.Trim().Length > 300)
        {
            throw new DomainException(
                ErrorCatalog.Common.ValidationFailed,
                validationErrors: new Dictionary<string, string[]>
                {
                    ["observation"] = ["La observación o referencia de comprobante es obligatoria (máx. 300 caracteres)."]
                });
        }

        var fiscalYear = await _fiscalYearRepository.GetActiveAsync(cancellationToken)
            ?? throw new DomainException(ErrorCatalog.Kardex.ActiveFiscalYearNotFound);

        var nowUtc = _clock.UtcNow;
        var movementDate = request.MovementDate ?? _clock.LaPazToday;
        var actorId = _currentUser.UserId;

        return await _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var member = await _memberRepository.GetByIdAsync(memberId, ct)
                ?? throw new DomainException(ErrorCatalog.Members.NotFound);

            var affiliation = await _affiliationRepository.GetActiveByMemberIdForUpdateAsync(member.Id, ct)
                ?? throw new DomainException(ErrorCatalog.Members.NoActiveAffiliation);

            var roundedAmount = Money.Round(request.Amount);
            var (prevBalance, resultBalance) = affiliation.ApplyPartialWithdrawal(roundedAmount);

            var movement = KardexMovement.Create(
                affiliationId: affiliation.Id,
                fiscalYearId: fiscalYear.Id,
                movementDate: movementDate,
                periodYear: movementDate.Year,
                periodMonth: movementDate.Month,
                movementType: KardexMovementType.RETIRO_PARCIAL,
                amount: -roundedAmount,
                previousBalance: prevBalance,
                resultingBalance: resultBalance,
                appliedRate: null,
                originMovementId: null,
                observation: request.Observation,
                createdBy: actorId,
                nowUtc: nowUtc);

            await _kardexRepository.AddAsync(movement, ct);
            await _unitOfWork.SaveChangesAsync(ct);

            return new KardexOperationResponse(
                MovementId: movement.Id,
                MemberId: member.Id,
                AffiliationId: affiliation.Id,
                MovementType: movement.MovementType.ToString(),
                Amount: movement.Amount,
                PreviousBalance: movement.PreviousBalance,
                ResultingBalance: movement.ResultingBalance,
                CreatedAt: movement.CreatedAtUtc);
        }, cancellationToken);
    }
}

/// <summary>
/// Liquida el 100% del saldo actual sin interés proporcional en 1 transacción ACID:
/// inserta RETIRO_DEFINITIVO, pasa afiliación a RETIRADA_RECUPERABLE, desactiva usuario,
/// revoca todos los refresh_tokens y cancela todas las pausas activas.
/// </summary>
public sealed class RegisterFinalWithdrawalUseCase
{
    private readonly IMemberRepository _memberRepository;
    private readonly IUserRepository _userRepository;
    private readonly IAffiliationRepository _affiliationRepository;
    private readonly IRefreshTokenRepository _refreshTokenRepository;
    private readonly IContributionPauseRepository _pauseRepository;
    private readonly IFiscalYearRepository _fiscalYearRepository;
    private readonly IKardexRepository _kardexRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUserService _currentUser;
    private readonly IDateTimeProvider _clock;

    public RegisterFinalWithdrawalUseCase(
        IMemberRepository memberRepository,
        IUserRepository userRepository,
        IAffiliationRepository affiliationRepository,
        IRefreshTokenRepository refreshTokenRepository,
        IContributionPauseRepository pauseRepository,
        IFiscalYearRepository fiscalYearRepository,
        IKardexRepository kardexRepository,
        IUnitOfWork unitOfWork,
        ICurrentUserService currentUser,
        IDateTimeProvider clock)
    {
        _memberRepository = memberRepository;
        _userRepository = userRepository;
        _affiliationRepository = affiliationRepository;
        _refreshTokenRepository = refreshTokenRepository;
        _pauseRepository = pauseRepository;
        _fiscalYearRepository = fiscalYearRepository;
        _kardexRepository = kardexRepository;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task<FinalWithdrawalResponse> ExecuteAsync(
        Guid memberId,
        FinalWithdrawalRequest request,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Observation) || request.Observation.Trim().Length > 300)
        {
            throw new DomainException(
                ErrorCatalog.Common.ValidationFailed,
                validationErrors: new Dictionary<string, string[]>
                {
                    ["observation"] = ["La observación o referencia de comprobante es obligatoria (máx. 300 caracteres)."]
                });
        }

        var fiscalYear = await _fiscalYearRepository.GetActiveAsync(cancellationToken)
            ?? throw new DomainException(ErrorCatalog.Kardex.ActiveFiscalYearNotFound);

        var nowUtc = _clock.UtcNow;
        var movementDate = request.MovementDate ?? _clock.LaPazToday;
        var adminId = _currentUser.UserId;

        return await _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var member = await _memberRepository.GetByIdAsync(memberId, ct)
                ?? throw new DomainException(ErrorCatalog.Members.NotFound);

            var user = await _userRepository.GetByIdAsync(member.UserId, ct)
                ?? throw new DomainException(ErrorCatalog.Members.NotFound);

            var affiliation = await _affiliationRepository.GetActiveByMemberIdForUpdateAsync(member.Id, ct)
                ?? throw new DomainException(ErrorCatalog.Members.NoActiveAffiliation);

            var (liquidated, minRecovery) = affiliation.ApplyFinalWithdrawal(nowUtc);

            var movement = KardexMovement.Create(
                affiliationId: affiliation.Id,
                fiscalYearId: fiscalYear.Id,
                movementDate: movementDate,
                periodYear: movementDate.Year,
                periodMonth: movementDate.Month,
                movementType: KardexMovementType.RETIRO_DEFINITIVO,
                amount: -liquidated,
                previousBalance: liquidated,
                resultingBalance: 0.00m,
                appliedRate: null,
                originMovementId: null,
                observation: request.Observation,
                createdBy: adminId,
                nowUtc: nowUtc);

            user.Deactivate(nowUtc);

            await _kardexRepository.AddAsync(movement, ct);
            await _refreshTokenRepository.RevokeAllByUserIdAsync(user.Id, ct);
            await _pauseRepository.CancelAllActiveByAffiliationIdAsync(affiliation.Id, adminId, nowUtc, ct);
            await _unitOfWork.SaveChangesAsync(ct);

            return new FinalWithdrawalResponse(
                MovementId: movement.Id,
                MemberId: member.Id,
                AffiliationId: affiliation.Id,
                AffiliationStatus: affiliation.Status.ToString(),
                LiquidatedAmount: liquidated,
                MinimumRecoveryAmount: minRecovery,
                ResultingBalance: 0.00m,
                Message: "Retiro definitivo procesado y cuenta desactivada correctamente.");
        }, cancellationToken);
    }
}
