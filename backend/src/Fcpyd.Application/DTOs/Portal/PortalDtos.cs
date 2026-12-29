namespace Fcpyd.Application.DTOs.Portal;

public sealed record PortalActiveAffiliationDto(
    Guid Id,
    int AffiliationNumber,
    int JoinYear,
    int JoinMonth,
    bool GracePeriodCompleted,
    decimal CurrentBalance);

public sealed record PortalFiscalYearSummaryDto(
    long FiscalYearId,
    string FiscalYearCode,
    decimal NetSavings,
    decimal InterestEarned,
    decimal SurplusEarned,
    decimal AccumulatedBalance);

public sealed record PortalMeResponse(
    Guid MemberId,
    string Ci,
    string? Complement,
    string FirstName,
    string LastName,
    string? Email,
    string? Phone,
    decimal MonthlyFee,
    PortalActiveAffiliationDto ActiveAffiliation,
    PortalFiscalYearSummaryDto? CurrentFiscalYearSummary);

public sealed record PortalFiscalYearItemDto(
    long FiscalYearId,
    string Code,
    DateOnly StartDate,
    DateOnly EndDate,
    bool IsClosed,
    bool RequiresMemberSignatureOnCertificate);

public sealed record PortalFiscalYearsResponse(IReadOnlyList<PortalFiscalYearItemDto> Items);

public sealed record PasswordResetAuditItemDto(
    long Id,
    Guid UserId,
    string Ci,
    string? Complement,
    string FullName,
    string EmailUsed,
    string? OriginIp,
    bool Completed,
    DateTime RequestedAt,
    DateTime? CompletedAt);

public sealed record PortalFeeChangeRequestItemDto(
    Guid Id,
    string ChangeType,
    decimal PreviousFee,
    decimal RequestedFee,
    int EffectiveYear,
    int EffectiveMonth,
    string Status,
    bool Applied,
    string? AdminObservation,
    DateTime CreatedAt);

public sealed record CreateFeeChangeRequestDto(
    decimal RequestedFee,
    int EffectiveYear,
    int EffectiveMonth,
    string? Phone);

public sealed record AdminFeeChangeRequestItemDto(
    Guid Id,
    Guid MemberId,
    string MemberCi,
    string? MemberComplement,
    string MemberFullName,
    string ChangeType,
    decimal PreviousFee,
    decimal RequestedFee,
    int EffectiveYear,
    int EffectiveMonth,
    string Status,
    bool Applied,
    string? AdminObservation,
    DateTime? ReviewedAt,
    DateTime CreatedAt);

public sealed record ApproveFeeChangeRequestDto(string? AdminObservation);

public sealed record RejectFeeChangeRequestDto(string AdminObservation);
