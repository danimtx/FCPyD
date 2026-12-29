using Fcpyd.Application.Common.Pagination;
using Fcpyd.Application.DTOs.Auth;
using Fcpyd.Application.DTOs.Portal;
using Fcpyd.Application.Ports.Persistence;
using Fcpyd.Application.Ports.Services;
using Fcpyd.Application.Validators;
using Fcpyd.Domain.Entities;
using Fcpyd.Domain.Enums;
using Fcpyd.Domain.Errors;
using Fcpyd.Domain.Exceptions;
using Fcpyd.Domain.ValueObjects;

namespace Fcpyd.Application.UseCases.FeeChangeRequests;

/// <summary>Historial de solicitudes de cambio de cuota del socio autenticado paginado por token.</summary>
public sealed class ListPortalFeeChangeRequestsUseCase
{
    public const string CursorKind = "portal_fee_requests";
    private sealed record RequestCursor(DateTime CreatedAtUtc, Guid LastId);

    private readonly ICurrentUserService _currentUser;
    private readonly IMemberRepository _memberRepository;
    private readonly IFeeChangeRequestRepository _requestRepository;

    public ListPortalFeeChangeRequestsUseCase(
        ICurrentUserService currentUser,
        IMemberRepository memberRepository,
        IFeeChangeRequestRepository requestRepository)
    {
        _currentUser = currentUser;
        _memberRepository = memberRepository;
        _requestRepository = requestRepository;
    }

    public async Task<CursorPagedResponse<PortalFeeChangeRequestItemDto>> ExecuteAsync(
        int? pageSize,
        string? pageToken,
        CancellationToken cancellationToken = default)
    {
        var validatedPageSize = CursorTokenSerializer.ValidatePageSize(pageSize, defaultPageSize: 25, maxPageSize: 100);
        RequestCursor? cursor = string.IsNullOrWhiteSpace(pageToken)
            ? null
            : CursorTokenSerializer.Decode<RequestCursor>(pageToken, CursorKind);

        var member = await _memberRepository.GetByUserIdAsync(_currentUser.UserId, cancellationToken)
            ?? throw new DomainException(ErrorCatalog.Members.NotFound);

        var rowsPlusOne = await _requestRepository.GetPagedByMemberAsync(
            member.Id, cursor?.CreatedAtUtc, cursor?.LastId, validatedPageSize + 1, cancellationToken);

        var hasMore = rowsPlusOne.Count > validatedPageSize;
        var pageRows = hasMore ? rowsPlusOne.Take(validatedPageSize).ToList() : rowsPlusOne.ToList();

        var items = pageRows.Select(MapPortalDto).ToList();

        string? nextPageToken = null;
        if (hasMore && pageRows.Count > 0)
        {
            var last = pageRows[^1];
            nextPageToken = CursorTokenSerializer.Encode(CursorKind, new RequestCursor(last.CreatedAtUtc, last.Id));
        }

        return new CursorPagedResponse<PortalFeeChangeRequestItemDto>(items, validatedPageSize, nextPageToken, hasMore);
    }

    internal static PortalFeeChangeRequestItemDto MapPortalDto(FeeChangeRequest r) =>
        new(
            Id: r.Id,
            ChangeType: r.ChangeType.ToString(),
            PreviousFee: Money.Round(r.PreviousFee),
            RequestedFee: Money.Round(r.RequestedFee),
            EffectiveYear: r.EffectiveYear,
            EffectiveMonth: r.EffectiveMonth,
            Status: r.Status.ToString(),
            Applied: r.Applied,
            AdminObservation: r.AdminObservation,
            CreatedAt: r.CreatedAtUtc);
}

/// <summary>
/// Crea una solicitud de cambio de cuota (SOCIO) con bloqueo FOR UPDATE en socios:
/// infiere INCREMENTO/DISMINUCION, exige máx. 1 PENDIENTE y exige/guarda phone cifrado si falta.
/// </summary>
public sealed class CreateFeeChangeRequestUseCase
{
    private readonly ICurrentUserService _currentUser;
    private readonly IMemberRepository _memberRepository;
    private readonly IAffiliationRepository _affiliationRepository;
    private readonly IFeeChangeRequestRepository _requestRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IPiiEncryptionService _piiEncryption;
    private readonly IDateTimeProvider _clock;

    public CreateFeeChangeRequestUseCase(
        ICurrentUserService currentUser,
        IMemberRepository memberRepository,
        IAffiliationRepository affiliationRepository,
        IFeeChangeRequestRepository requestRepository,
        IUnitOfWork unitOfWork,
        IPiiEncryptionService piiEncryption,
        IDateTimeProvider clock)
    {
        _currentUser = currentUser;
        _memberRepository = memberRepository;
        _affiliationRepository = affiliationRepository;
        _requestRepository = requestRepository;
        _unitOfWork = unitOfWork;
        _piiEncryption = piiEncryption;
        _clock = clock;
    }

    public async Task<PortalFeeChangeRequestItemDto> ExecuteAsync(
        CreateFeeChangeRequestDto request,
        CancellationToken cancellationToken = default)
    {
        var todayLaPaz = _clock.LaPazToday;
        if (request.EffectiveMonth < 1 || request.EffectiveMonth > 12 ||
            request.EffectiveYear < todayLaPaz.Year ||
            (request.EffectiveYear == todayLaPaz.Year && request.EffectiveMonth < todayLaPaz.Month))
        {
            throw new DomainException(
                ErrorCatalog.Common.ValidationFailed,
                validationErrors: new Dictionary<string, string[]>
                {
                    ["effectiveMonth"] = ["El periodo efectivo debe ser el mes actual o un mes futuro."]
                });
        }

        var normalizedPhone = InputValidators.ValidateOptionalPhone(request.Phone);
        var nowUtc = _clock.UtcNow;

        return await _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var memberRef = await _memberRepository.GetByUserIdAsync(_currentUser.UserId, ct)
                ?? throw new DomainException(ErrorCatalog.Members.NotFound);

            // Bloqueo pesimista sobre el socio para evitar doble solicitud PENDIENTE por doble clic
            var member = await _memberRepository.GetByIdForUpdateAsync(memberRef.Id, ct)
                ?? throw new DomainException(ErrorCatalog.Members.NotFound);

            _ = await _affiliationRepository.GetActiveByMemberIdAsync(member.Id, ct)
                ?? throw new DomainException(ErrorCatalog.Members.NoActiveAffiliation);

            if (await _requestRepository.HasPendingByMemberIdAsync(member.Id, ct))
                throw new DomainException(ErrorCatalog.FeeChangeRequests.PendingRequestExists);

            if (string.IsNullOrWhiteSpace(member.PhoneEncrypted) && string.IsNullOrWhiteSpace(normalizedPhone))
                throw new DomainException(ErrorCatalog.FeeChangeRequests.PhoneRequired);

            if (!string.IsNullOrWhiteSpace(normalizedPhone))
            {
                member.UpdatePhone(_piiEncryption.Encrypt(normalizedPhone), nowUtc);
            }

            var entity = FeeChangeRequest.Create(
                member.Id,
                member.MonthlyFee,
                request.RequestedFee,
                request.EffectiveYear,
                request.EffectiveMonth,
                nowUtc);

            await _requestRepository.AddAsync(entity, ct);
            await _unitOfWork.SaveChangesAsync(ct);

            return ListPortalFeeChangeRequestsUseCase.MapPortalDto(entity);
        }, cancellationToken);
    }
}

/// <summary>Cancela la propia solicitud del socio pasando a CANCELADA solo si sigue PENDIENTE.</summary>
public sealed class CancelFeeChangeRequestUseCase
{
    private readonly ICurrentUserService _currentUser;
    private readonly IMemberRepository _memberRepository;
    private readonly IFeeChangeRequestRepository _requestRepository;
    private readonly IUnitOfWork _unitOfWork;

    public CancelFeeChangeRequestUseCase(
        ICurrentUserService currentUser,
        IMemberRepository memberRepository,
        IFeeChangeRequestRepository requestRepository,
        IUnitOfWork unitOfWork)
    {
        _currentUser = currentUser;
        _memberRepository = memberRepository;
        _requestRepository = requestRepository;
        _unitOfWork = unitOfWork;
    }

    public async Task<MessageResponse> ExecuteAsync(Guid requestId, CancellationToken cancellationToken = default)
    {
        var member = await _memberRepository.GetByUserIdAsync(_currentUser.UserId, cancellationToken)
            ?? throw new DomainException(ErrorCatalog.Members.NotFound);

        await _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var entity = await _requestRepository.GetByIdForUpdateAsync(requestId, ct);
            if (entity is null || entity.MemberId != member.Id)
                throw new DomainException(ErrorCatalog.FeeChangeRequests.NotFound);

            entity.Cancel();
            await _unitOfWork.SaveChangesAsync(ct);
        }, cancellationToken);

        return new MessageResponse("Solicitud de cambio de cuota cancelada correctamente.");
    }
}

/// <summary>Bandeja administrativa de solicitudes de cambio de cuota paginada por token.</summary>
public sealed class ListAdminFeeChangeRequestsUseCase
{
    public const string CursorKind = "admin_fee_requests";
    private sealed record AdminRequestCursor(DateTime CreatedAtUtc, Guid LastId);

    private readonly IFeeChangeRequestRepository _requestRepository;
    private readonly IMemberRepository _memberRepository;
    private readonly IPiiEncryptionService _piiEncryption;

    public ListAdminFeeChangeRequestsUseCase(
        IFeeChangeRequestRepository requestRepository,
        IMemberRepository memberRepository,
        IPiiEncryptionService piiEncryption)
    {
        _requestRepository = requestRepository;
        _memberRepository = memberRepository;
        _piiEncryption = piiEncryption;
    }

    public async Task<CursorPagedResponse<AdminFeeChangeRequestItemDto>> ExecuteAsync(
        string? status,
        int? pageSize,
        string? pageToken,
        CancellationToken cancellationToken = default)
    {
        var validatedPageSize = CursorTokenSerializer.ValidatePageSize(pageSize, defaultPageSize: 25, maxPageSize: 100);

        FeeChangeRequestStatus? statusFilter = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!Enum.TryParse<FeeChangeRequestStatus>(status.Trim(), ignoreCase: true, out var parsed))
            {
                throw new DomainException(
                    ErrorCatalog.Common.ValidationFailed,
                    validationErrors: new Dictionary<string, string[]>
                    {
                        ["status"] = ["El estado debe ser PENDIENTE, APROBADA, RECHAZADA o CANCELADA."]
                    });
            }

            statusFilter = parsed;
        }

        AdminRequestCursor? cursor = string.IsNullOrWhiteSpace(pageToken)
            ? null
            : CursorTokenSerializer.Decode<AdminRequestCursor>(pageToken, CursorKind);

        var rowsPlusOne = await _requestRepository.GetPagedAdminAsync(
            statusFilter, cursor?.CreatedAtUtc, cursor?.LastId, validatedPageSize + 1, cancellationToken);

        var hasMore = rowsPlusOne.Count > validatedPageSize;
        var pageRows = hasMore ? rowsPlusOne.Take(validatedPageSize).ToList() : rowsPlusOne.ToList();

        var memberIds = pageRows.Select(r => r.MemberId).Distinct().ToList();
        var membersById = await _memberRepository.GetByIdsAsync(memberIds, cancellationToken);

        var items = pageRows.Select(r =>
        {
            membersById.TryGetValue(r.MemberId, out var m);
            var ci = m is not null ? _piiEncryption.Decrypt(m.CiEncrypted) : string.Empty;
            var comp = m is not null ? _piiEncryption.DecryptNullable(m.ComplementEncrypted) : null;
            var fullName = m is not null
                ? $"{_piiEncryption.Decrypt(m.FirstNameEncrypted)} {_piiEncryption.Decrypt(m.LastNameEncrypted)}"
                : string.Empty;

            return new AdminFeeChangeRequestItemDto(
                Id: r.Id,
                MemberId: r.MemberId,
                MemberCi: ci,
                MemberComplement: comp,
                MemberFullName: fullName,
                ChangeType: r.ChangeType.ToString(),
                PreviousFee: Money.Round(r.PreviousFee),
                RequestedFee: Money.Round(r.RequestedFee),
                EffectiveYear: r.EffectiveYear,
                EffectiveMonth: r.EffectiveMonth,
                Status: r.Status.ToString(),
                Applied: r.Applied,
                AdminObservation: r.AdminObservation,
                ReviewedAt: r.ReviewedAtUtc,
                CreatedAt: r.CreatedAtUtc);
        }).ToList();

        string? nextPageToken = null;
        if (hasMore && pageRows.Count > 0)
        {
            var last = pageRows[^1];
            nextPageToken = CursorTokenSerializer.Encode(CursorKind, new AdminRequestCursor(last.CreatedAtUtc, last.Id));
        }

        return new CursorPagedResponse<AdminFeeChangeRequestItemDto>(items, validatedPageSize, nextPageToken, hasMore);
    }
}

/// <summary>Aprueba una solicitud PENDIENTE manteniendo aplicada = false para que el Worker la aplique en su mes efectivo.</summary>
public sealed class ApproveFeeChangeRequestUseCase
{
    private readonly ICurrentUserService _currentUser;
    private readonly IFeeChangeRequestRepository _requestRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IDateTimeProvider _clock;

    public ApproveFeeChangeRequestUseCase(
        ICurrentUserService currentUser,
        IFeeChangeRequestRepository requestRepository,
        IUnitOfWork unitOfWork,
        IDateTimeProvider clock)
    {
        _currentUser = currentUser;
        _requestRepository = requestRepository;
        _unitOfWork = unitOfWork;
        _clock = clock;
    }

    public async Task<PortalFeeChangeRequestItemDto> ExecuteAsync(
        Guid requestId,
        ApproveFeeChangeRequestDto? request,
        CancellationToken cancellationToken = default)
    {
        return await _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var entity = await _requestRepository.GetByIdForUpdateAsync(requestId, ct)
                ?? throw new DomainException(ErrorCatalog.FeeChangeRequests.NotFound);

            entity.Approve(_currentUser.UserId, request?.AdminObservation, _clock.UtcNow);
            await _unitOfWork.SaveChangesAsync(ct);

            return ListPortalFeeChangeRequestsUseCase.MapPortalDto(entity);
        }, cancellationToken);
    }
}

/// <summary>Rechaza una solicitud PENDIENTE exigiendo adminObservation obligatoria.</summary>
public sealed class RejectFeeChangeRequestUseCase
{
    private readonly ICurrentUserService _currentUser;
    private readonly IFeeChangeRequestRepository _requestRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IDateTimeProvider _clock;

    public RejectFeeChangeRequestUseCase(
        ICurrentUserService currentUser,
        IFeeChangeRequestRepository requestRepository,
        IUnitOfWork unitOfWork,
        IDateTimeProvider clock)
    {
        _currentUser = currentUser;
        _requestRepository = requestRepository;
        _unitOfWork = unitOfWork;
        _clock = clock;
    }

    public async Task<PortalFeeChangeRequestItemDto> ExecuteAsync(
        Guid requestId,
        RejectFeeChangeRequestDto request,
        CancellationToken cancellationToken = default)
    {
        return await _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var entity = await _requestRepository.GetByIdForUpdateAsync(requestId, ct)
                ?? throw new DomainException(ErrorCatalog.FeeChangeRequests.NotFound);

            entity.Reject(_currentUser.UserId, request.AdminObservation, _clock.UtcNow);
            await _unitOfWork.SaveChangesAsync(ct);

            return ListPortalFeeChangeRequestsUseCase.MapPortalDto(entity);
        }, cancellationToken);
    }
}
