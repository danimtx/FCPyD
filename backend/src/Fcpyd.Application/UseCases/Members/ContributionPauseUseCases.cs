using Fcpyd.Application.DTOs.Auth;
using Fcpyd.Application.DTOs.Members;
using Fcpyd.Application.Ports.Persistence;
using Fcpyd.Application.Ports.Services;
using Fcpyd.Domain.Entities;
using Fcpyd.Domain.Enums;
using Fcpyd.Domain.Errors;
using Fcpyd.Domain.Exceptions;
using Fcpyd.Domain.ValueObjects;

namespace Fcpyd.Application.UseCases.Members;

/// <summary>
/// Lista el historial de pausas activas e inactivas de aportes automáticos de un socio.
/// </summary>
public sealed class ListContributionPausesUseCase
{
    private readonly IMemberRepository _memberRepository;
    private readonly IContributionPauseRepository _pauseRepository;

    public ListContributionPausesUseCase(
        IMemberRepository memberRepository,
        IContributionPauseRepository pauseRepository)
    {
        _memberRepository = memberRepository;
        _pauseRepository = pauseRepository;
    }

    public async Task<MemberContributionPausesResponse> ExecuteAsync(Guid memberId, CancellationToken cancellationToken = default)
    {
        _ = await _memberRepository.GetByIdAsync(memberId, cancellationToken)
            ?? throw new DomainException(ErrorCatalog.Members.NotFound);

        var pauses = await _pauseRepository.GetByMemberIdAsync(memberId, cancellationToken);
        var items = pauses.Select(MapToDto).ToList();

        return new MemberContributionPausesResponse(memberId, items);
    }

    internal static ContributionPauseItemDto MapToDto(ContributionPause p) =>
        new(
            Id: p.Id,
            Type: p.Type.ToString(),
            StartYear: p.StartYear,
            StartMonth: p.StartMonth,
            Periods: p.Periods?.Select(x => new PausePeriodDto(x.Year, x.Month)).ToList(),
            Reason: p.Reason,
            IsActive: p.IsActive,
            CreatedAt: p.CreatedAtUtc);
}

/// <summary>
/// Crea una pausa de aportes automáticos (FROM_DATE_INDEFINITE o SPECIFIC_PERIODS)
/// sobre la afiliación ACTIVA del socio, sin desactivar la cuenta ni frenar intereses.
/// </summary>
public sealed class CreateContributionPauseUseCase
{
    private readonly IMemberRepository _memberRepository;
    private readonly IAffiliationRepository _affiliationRepository;
    private readonly IContributionPauseRepository _pauseRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUserService _currentUser;
    private readonly IDateTimeProvider _clock;

    public CreateContributionPauseUseCase(
        IMemberRepository memberRepository,
        IAffiliationRepository affiliationRepository,
        IContributionPauseRepository pauseRepository,
        IUnitOfWork unitOfWork,
        ICurrentUserService currentUser,
        IDateTimeProvider clock)
    {
        _memberRepository = memberRepository;
        _affiliationRepository = affiliationRepository;
        _pauseRepository = pauseRepository;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task<ContributionPauseItemDto> ExecuteAsync(
        Guid memberId,
        CreateContributionPauseRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!Enum.TryParse<ContributionPauseType>(request.Type?.Trim(), ignoreCase: true, out var pauseType))
        {
            throw new DomainException(
                ErrorCatalog.Common.ValidationFailed,
                validationErrors: new Dictionary<string, string[]>
                {
                    ["type"] = ["El tipo de pausa debe ser FROM_DATE_INDEFINITE o SPECIFIC_PERIODS."]
                });
        }

        _ = await _memberRepository.GetByIdAsync(memberId, cancellationToken)
            ?? throw new DomainException(ErrorCatalog.Members.NotFound);

        var activeAffiliation = await _affiliationRepository.GetActiveByMemberIdAsync(memberId, cancellationToken)
            ?? throw new DomainException(ErrorCatalog.Members.NoActiveAffiliation);

        var nowUtc = _clock.UtcNow;
        var adminId = _currentUser.UserId;
        ContributionPause pause;

        if (pauseType == ContributionPauseType.FROM_DATE_INDEFINITE)
        {
            if (!request.StartYear.HasValue || !request.StartMonth.HasValue)
            {
                throw new DomainException(
                    ErrorCatalog.Common.ValidationFailed,
                    validationErrors: new Dictionary<string, string[]>
                    {
                        ["startYear"] = ["Para pausas indefinidas debes indicar startYear y startMonth."]
                    });
            }

            pause = ContributionPause.CreateFromDateIndefinite(
                activeAffiliation.Id,
                request.StartYear.Value,
                request.StartMonth.Value,
                request.Reason,
                adminId,
                nowUtc);
        }
        else
        {
            if (request.Periods is null || request.Periods.Count == 0)
            {
                throw new DomainException(
                    ErrorCatalog.Common.ValidationFailed,
                    validationErrors: new Dictionary<string, string[]>
                    {
                        ["periods"] = ["Debes proporcionar al menos un periodo { year, month }."]
                    });
            }

            var domainPeriods = request.Periods.Select(p => PausePeriod.Create(p.Year, p.Month));
            pause = ContributionPause.CreateSpecificPeriods(
                activeAffiliation.Id,
                domainPeriods,
                request.Reason,
                adminId,
                nowUtc);
        }

        await _pauseRepository.AddAsync(pause, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return ListContributionPausesUseCase.MapToDto(pause);
    }
}

/// <summary>
/// Cancela una pausa de aportes automáticos (isActive = false) para reanudar abonos desde el siguiente periodo.
/// </summary>
public sealed class CancelContributionPauseUseCase
{
    private readonly IMemberRepository _memberRepository;
    private readonly IContributionPauseRepository _pauseRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUserService _currentUser;
    private readonly IDateTimeProvider _clock;

    public CancelContributionPauseUseCase(
        IMemberRepository memberRepository,
        IContributionPauseRepository pauseRepository,
        IUnitOfWork unitOfWork,
        ICurrentUserService currentUser,
        IDateTimeProvider clock)
    {
        _memberRepository = memberRepository;
        _pauseRepository = pauseRepository;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task<MessageResponse> ExecuteAsync(
        Guid memberId,
        Guid pauseId,
        CancellationToken cancellationToken = default)
    {
        _ = await _memberRepository.GetByIdAsync(memberId, cancellationToken)
            ?? throw new DomainException(ErrorCatalog.Members.NotFound);

        var pause = await _pauseRepository.GetByIdAndMemberIdAsync(pauseId, memberId, cancellationToken)
            ?? throw new DomainException(ErrorCatalog.Members.ContributionPauseNotFound);

        pause.Cancel(_currentUser.UserId, _clock.UtcNow);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return new MessageResponse("Pausa de aportes cancelada correctamente.");
    }
}
