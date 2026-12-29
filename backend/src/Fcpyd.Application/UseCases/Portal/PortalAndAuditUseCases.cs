using Fcpyd.Application.Common.Pagination;
using Fcpyd.Application.DTOs.Kardex;
using Fcpyd.Application.DTOs.Portal;
using Fcpyd.Application.Ports.Persistence;
using Fcpyd.Application.Ports.Services;
using Fcpyd.Application.UseCases.Kardex;
using Fcpyd.Domain.Enums;
using Fcpyd.Domain.Errors;
using Fcpyd.Domain.Exceptions;
using Fcpyd.Domain.ValueObjects;

namespace Fcpyd.Application.UseCases.Portal;

/// <summary>
/// Perfil del socio autenticado derivado exclusivamente del claim sub (UserId) del JWT
/// y aislado estrictamente a su afiliación activa.
/// </summary>
public sealed class GetPortalMeUseCase
{
    private readonly ICurrentUserService _currentUser;
    private readonly IUserRepository _userRepository;
    private readonly IMemberRepository _memberRepository;
    private readonly IAffiliationRepository _affiliationRepository;
    private readonly IFiscalYearRepository _fiscalYearRepository;
    private readonly IKardexRepository _kardexRepository;
    private readonly IPiiEncryptionService _piiEncryption;

    public GetPortalMeUseCase(
        ICurrentUserService currentUser,
        IUserRepository userRepository,
        IMemberRepository memberRepository,
        IAffiliationRepository affiliationRepository,
        IFiscalYearRepository fiscalYearRepository,
        IKardexRepository kardexRepository,
        IPiiEncryptionService piiEncryption)
    {
        _currentUser = currentUser;
        _userRepository = userRepository;
        _memberRepository = memberRepository;
        _affiliationRepository = affiliationRepository;
        _fiscalYearRepository = fiscalYearRepository;
        _kardexRepository = kardexRepository;
        _piiEncryption = piiEncryption;
    }

    public async Task<PortalMeResponse> ExecuteAsync(CancellationToken cancellationToken = default)
    {
        var userId = _currentUser.UserId;
        var user = await _userRepository.GetByIdAsync(userId, cancellationToken)
            ?? throw new DomainException(ErrorCatalog.Common.Unauthorized);

        var member = await _memberRepository.GetByUserIdAsync(userId, cancellationToken)
            ?? throw new DomainException(ErrorCatalog.Members.NotFound);

        var activeAffiliation = await _affiliationRepository.GetActiveByMemberIdAsync(member.Id, cancellationToken)
            ?? throw new DomainException(ErrorCatalog.Members.NoActiveAffiliation);

        var activeFiscalYear = await _fiscalYearRepository.GetActiveAsync(cancellationToken);
        PortalFiscalYearSummaryDto? summaryDto = null;

        if (activeFiscalYear is not null)
        {
            var movements = await _kardexRepository.GetByAffiliationAndFiscalYearAsync(
                activeAffiliation.Id,
                activeFiscalYear.Id,
                cancellationToken);

            var interestEarned = Money.Round(movements
                .Where(m => m.MovementType is KardexMovementType.INTERES_TRIMESTRAL or KardexMovementType.EXTORNO_INTERES)
                .Sum(m => m.Amount));

            var surplusEarned = Money.Round(movements
                .Where(m => m.MovementType == KardexMovementType.EXCEDENTE_ANUAL)
                .Sum(m => m.Amount));

            var accumulated = Money.Round(activeAffiliation.CurrentBalance);
            var netSavings = Money.Round(accumulated - interestEarned - surplusEarned);

            summaryDto = new PortalFiscalYearSummaryDto(
                FiscalYearId: activeFiscalYear.Id,
                FiscalYearCode: activeFiscalYear.Code,
                NetSavings: netSavings,
                InterestEarned: interestEarned,
                SurplusEarned: surplusEarned,
                AccumulatedBalance: accumulated);
        }

        return new PortalMeResponse(
            MemberId: member.Id,
            Ci: _piiEncryption.Decrypt(member.CiEncrypted),
            Complement: _piiEncryption.DecryptNullable(member.ComplementEncrypted),
            FirstName: _piiEncryption.Decrypt(member.FirstNameEncrypted),
            LastName: _piiEncryption.Decrypt(member.LastNameEncrypted),
            Email: _piiEncryption.DecryptNullable(user.EmailEncrypted),
            Phone: _piiEncryption.DecryptNullable(member.PhoneEncrypted),
            MonthlyFee: Money.Round(member.MonthlyFee),
            ActiveAffiliation: new PortalActiveAffiliationDto(
                Id: activeAffiliation.Id,
                AffiliationNumber: activeAffiliation.AffiliationNumber,
                JoinYear: activeAffiliation.JoinYear,
                JoinMonth: activeAffiliation.JoinMonth,
                GracePeriodCompleted: activeAffiliation.GracePeriodCompleted,
                CurrentBalance: Money.Round(activeAffiliation.CurrentBalance)),
            CurrentFiscalYearSummary: summaryDto);
    }
}

/// <summary>
/// Lista todas las gestiones en las que participa la afiliación activa del socio
/// indicando requiresMemberSignatureOnCertificate.
/// </summary>
public sealed class GetPortalFiscalYearsUseCase
{
    private readonly ICurrentUserService _currentUser;
    private readonly IMemberRepository _memberRepository;
    private readonly IAffiliationRepository _affiliationRepository;
    private readonly IKardexRepository _kardexRepository;
    private readonly IFiscalYearRepository _fiscalYearRepository;

    public GetPortalFiscalYearsUseCase(
        ICurrentUserService currentUser,
        IMemberRepository memberRepository,
        IAffiliationRepository affiliationRepository,
        IKardexRepository kardexRepository,
        IFiscalYearRepository fiscalYearRepository)
    {
        _currentUser = currentUser;
        _memberRepository = memberRepository;
        _affiliationRepository = affiliationRepository;
        _kardexRepository = kardexRepository;
        _fiscalYearRepository = fiscalYearRepository;
    }

    public async Task<PortalFiscalYearsResponse> ExecuteAsync(CancellationToken cancellationToken = default)
    {
        var member = await _memberRepository.GetByUserIdAsync(_currentUser.UserId, cancellationToken)
            ?? throw new DomainException(ErrorCatalog.Members.NotFound);

        var activeAffiliation = await _affiliationRepository.GetActiveByMemberIdAsync(member.Id, cancellationToken)
            ?? throw new DomainException(ErrorCatalog.Members.NoActiveAffiliation);

        var fiscalYearIds = (await _kardexRepository.GetDistinctFiscalYearIdsByAffiliationAsync(
            activeAffiliation.Id, cancellationToken)).ToList();

        var activeFy = await _fiscalYearRepository.GetActiveAsync(cancellationToken);
        if (activeFy is not null && !fiscalYearIds.Contains(activeFy.Id))
            fiscalYearIds.Add(activeFy.Id);

        var fiscalYears = await _fiscalYearRepository.GetByIdsAsync(fiscalYearIds, cancellationToken);

        var items = fiscalYears
            .OrderBy(f => f.StartDate)
            .Select(f => new PortalFiscalYearItemDto(
                FiscalYearId: f.Id,
                Code: f.Code,
                StartDate: f.StartDate,
                EndDate: f.EndDate,
                IsClosed: f.IsClosed,
                RequiresMemberSignatureOnCertificate: f.CertificateRequiresMemberSignature))
            .ToList();

        return new PortalFiscalYearsResponse(items);
    }
}

/// <summary>
/// Consulta el Kardex inmutable del socio autenticado (únicamente afiliación activa) paginado por token.
/// </summary>
public sealed class GetPortalKardexUseCase
{
    private readonly ICurrentUserService _currentUser;
    private readonly IMemberRepository _memberRepository;
    private readonly IAffiliationRepository _affiliationRepository;
    private readonly GetMemberKardexUseCase _kardexUseCase;

    public GetPortalKardexUseCase(
        ICurrentUserService currentUser,
        IMemberRepository memberRepository,
        IAffiliationRepository affiliationRepository,
        GetMemberKardexUseCase kardexUseCase)
    {
        _currentUser = currentUser;
        _memberRepository = memberRepository;
        _affiliationRepository = affiliationRepository;
        _kardexUseCase = kardexUseCase;
    }

    public async Task<MemberKardexResponse> ExecuteAsync(
        long? fiscalYearId,
        int? pageSize,
        string? pageToken,
        CancellationToken cancellationToken = default)
    {
        var member = await _memberRepository.GetByUserIdAsync(_currentUser.UserId, cancellationToken)
            ?? throw new DomainException(ErrorCatalog.Members.NotFound);

        var activeAffiliation = await _affiliationRepository.GetActiveByMemberIdAsync(member.Id, cancellationToken)
            ?? throw new DomainException(ErrorCatalog.Members.NoActiveAffiliation);

        return await _kardexUseCase.ExecuteForAffiliationAsync(
            member.Id,
            activeAffiliation,
            fiscalYearId,
            type: null,
            pageSize,
            pageToken,
            requireParticipation: fiscalYearId.HasValue,
            cancellationToken);
    }
}

/// <summary>
/// Consulta de auditoría de reseteos de contraseña (solo lectura, ADMINISTRADOR, paginado por token).
/// </summary>
public sealed class ListPasswordResetAuditsUseCase
{
    public const string CursorKind = "audit_reset";
    private sealed record AuditCursor(DateTime RequestedAtUtc, long LastId);

    private readonly IPasswordResetAuditRepository _auditRepository;
    private readonly IMemberRepository _memberRepository;
    private readonly IUserRepository _userRepository;
    private readonly IPiiEncryptionService _piiEncryption;

    public ListPasswordResetAuditsUseCase(
        IPasswordResetAuditRepository auditRepository,
        IMemberRepository memberRepository,
        IUserRepository userRepository,
        IPiiEncryptionService piiEncryption)
    {
        _auditRepository = auditRepository;
        _memberRepository = memberRepository;
        _userRepository = userRepository;
        _piiEncryption = piiEncryption;
    }

    public async Task<CursorPagedResponse<PasswordResetAuditItemDto>> ExecuteAsync(
        DateOnly? from,
        DateOnly? to,
        bool? completed,
        int? pageSize,
        string? pageToken,
        CancellationToken cancellationToken = default)
    {
        var validatedPageSize = CursorTokenSerializer.ValidatePageSize(pageSize, defaultPageSize: 25, maxPageSize: 100);

        if (from.HasValue && to.HasValue && from.Value > to.Value)
        {
            throw new DomainException(
                ErrorCatalog.Common.ValidationFailed,
                validationErrors: new Dictionary<string, string[]>
                {
                    ["from"] = ["La fecha 'from' no puede ser posterior a 'to'."]
                });
        }

        AuditCursor? cursor = null;
        if (!string.IsNullOrWhiteSpace(pageToken))
        {
            cursor = CursorTokenSerializer.Decode<AuditCursor>(pageToken, CursorKind);
        }

        DateTime? fromUtc = from.HasValue ? DateTime.SpecifyKind(from.Value.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc) : null;
        DateTime? toUtc = to.HasValue ? DateTime.SpecifyKind(to.Value.ToDateTime(TimeOnly.MaxValue), DateTimeKind.Utc) : null;

        var rowsPlusOne = await _auditRepository.GetPagedAsync(
            fromUtc,
            toUtc,
            completed,
            cursor?.RequestedAtUtc,
            cursor?.LastId,
            validatedPageSize + 1,
            cancellationToken);

        var hasMore = rowsPlusOne.Count > validatedPageSize;
        var pageRows = hasMore ? rowsPlusOne.Take(validatedPageSize).ToList() : rowsPlusOne.ToList();

        var userIds = pageRows.Select(r => r.UserId).Distinct().ToList();
        var membersByUserId = await _memberRepository.GetByUserIdsAsync(userIds, cancellationToken);

        var items = new List<PasswordResetAuditItemDto>(pageRows.Count);
        foreach (var row in pageRows)
        {
            string ci;
            string? complement;
            string fullName;

            if (membersByUserId.TryGetValue(row.UserId, out var member))
            {
                ci = _piiEncryption.Decrypt(member.CiEncrypted);
                complement = _piiEncryption.DecryptNullable(member.ComplementEncrypted);
                fullName = $"{_piiEncryption.Decrypt(member.FirstNameEncrypted)} {_piiEncryption.Decrypt(member.LastNameEncrypted)}";
            }
            else
            {
                var user = await _userRepository.GetByIdAsync(row.UserId, cancellationToken);
                ci = user is not null ? _piiEncryption.Decrypt(user.CiEncrypted) : string.Empty;
                complement = user is not null ? _piiEncryption.DecryptNullable(user.ComplementEncrypted) : null;
                fullName = user?.Role.ToString() ?? "USUARIO";
            }

            items.Add(new PasswordResetAuditItemDto(
                Id: row.Id,
                UserId: row.UserId,
                Ci: ci,
                Complement: complement,
                FullName: fullName,
                EmailUsed: _piiEncryption.Decrypt(row.EmailUsedEncrypted),
                OriginIp: row.OriginIp,
                Completed: row.Completed,
                RequestedAt: row.RequestedAtUtc,
                CompletedAt: row.CompletedAtUtc));
        }

        string? nextPageToken = null;
        if (hasMore && pageRows.Count > 0)
        {
            var last = pageRows[^1];
            nextPageToken = CursorTokenSerializer.Encode(CursorKind, new AuditCursor(last.RequestedAtUtc, last.Id));
        }

        return new CursorPagedResponse<PasswordResetAuditItemDto>(items, validatedPageSize, nextPageToken, hasMore);
    }
}
