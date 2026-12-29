namespace Fcpyd.Application.DTOs.Members;

public sealed record MemberListItemDto(
    Guid Id,
    string Ci,
    string? Complement,
    string FirstName,
    string LastName,
    decimal MonthlyFee,
    int JoinYear,
    int JoinMonth,
    string AffiliationStatus,
    bool HasActiveContributionPause,
    decimal CurrentBalance);

public sealed record ActiveAffiliationSummaryDto(
    Guid Id,
    int AffiliationNumber,
    int JoinYear,
    int JoinMonth,
    string Status,
    bool GracePeriodCompleted,
    int GraceContributionsCount,
    decimal GraceContributionsAmount);

public sealed record MemberFiscalYearSummaryDto(
    string FiscalYearCode,
    decimal NetSavingsThisYear,
    decimal InterestEarnedThisYear,
    decimal AccumulatedBalance);

public sealed record MemberDetailDto(
    Guid Id,
    Guid UserId,
    string Ci,
    string? Complement,
    string FirstName,
    string LastName,
    string? Email,
    bool EmailVerified,
    string? Phone,
    bool IsUserActive,
    decimal MonthlyFee,
    ActiveAffiliationSummaryDto? ActiveAffiliation,
    MemberFiscalYearSummaryDto? CurrentFiscalYearSummary);

public sealed record AffiliationHistoryItemDto(
    Guid Id,
    int AffiliationNumber,
    int JoinYear,
    int JoinMonth,
    string Status,
    decimal? FinalWithdrawalAmount,
    DateTime? FinalWithdrawalDate,
    decimal CurrentBalance,
    bool IsRecoverable);

public sealed record MemberAffiliationsResponse(
    Guid MemberId,
    string Ci,
    string? Complement,
    IReadOnlyList<AffiliationHistoryItemDto> Affiliations);

public sealed record CreateMemberRequest(
    string Ci,
    string? Complement,
    string FirstName,
    string LastName,
    string Email,
    string? Phone,
    decimal MonthlyFee,
    decimal? InitialDepositAmount,
    int JoinYear,
    int JoinMonth);

public sealed record CreateMemberResponse(
    Guid Id,
    Guid UserId,
    Guid AffiliationId,
    string Ci,
    string? Complement,
    string FullName,
    string Email,
    string? Phone,
    decimal MonthlyFee,
    decimal CurrentBalance);

public sealed record UpdateMemberRequest(
    string Ci,
    string? Complement,
    string FirstName,
    string LastName,
    string? Email,
    string? Phone);

public sealed record UpdateMemberResponse(
    Guid Id,
    string Ci,
    string? Complement,
    string FirstName,
    string LastName,
    string? Email,
    string? Phone,
    bool EmailVerified);

public sealed record RejoinMemberRequest(
    string Mode,
    decimal? InitialDepositAmount,
    decimal MonthlyFee,
    int RejoinYear,
    int RejoinMonth);

public sealed record RejoinMemberResponse(
    Guid MemberId,
    Guid AffiliationId,
    int AffiliationNumber,
    string Mode,
    string Status,
    decimal CurrentBalance,
    bool GracePeriodCompleted,
    string Message);

public sealed record PausePeriodDto(int Year, int Month);

public sealed record ContributionPauseItemDto(
    Guid Id,
    string Type,
    int? StartYear,
    int? StartMonth,
    IReadOnlyList<PausePeriodDto>? Periods,
    string Reason,
    bool IsActive,
    DateTime CreatedAt);

public sealed record MemberContributionPausesResponse(
    Guid MemberId,
    IReadOnlyList<ContributionPauseItemDto> Pauses);

public sealed record CreateContributionPauseRequest(
    string Type,
    int? StartYear,
    int? StartMonth,
    IReadOnlyList<PausePeriodDto>? Periods,
    string Reason);
