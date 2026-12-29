namespace Fcpyd.Application.DTOs.Kardex;

public sealed record RegisterManualContributionRequest(
    int PeriodYear,
    int PeriodMonth,
    decimal? Amount,
    DateOnly? MovementDate,
    string? Observation);

public sealed record PartialWithdrawalRequest(
    decimal Amount,
    DateOnly? MovementDate,
    string Observation);

public sealed record FinalWithdrawalRequest(
    DateOnly? MovementDate,
    string Observation);

public sealed record KardexOperationResponse(
    long MovementId,
    Guid MemberId,
    Guid AffiliationId,
    string MovementType,
    decimal Amount,
    decimal PreviousBalance,
    decimal ResultingBalance,
    DateTime CreatedAt);

public sealed record FinalWithdrawalResponse(
    long MovementId,
    Guid MemberId,
    Guid AffiliationId,
    string AffiliationStatus,
    decimal LiquidatedAmount,
    decimal MinimumRecoveryAmount,
    decimal ResultingBalance,
    string Message);

public sealed record KardexSummaryDto(
    decimal OpeningBalance,
    decimal TotalContributions,
    decimal TotalInterest,
    decimal TotalSurplus,
    decimal TotalDiscounts,
    decimal TotalWithdrawals,
    decimal CurrentBalance);

public sealed record KardexMovementItemDto(
    long Id,
    DateOnly MovementDate,
    int PeriodYear,
    int PeriodMonth,
    string MovementType,
    decimal Amount,
    decimal PreviousBalance,
    decimal ResultingBalance,
    decimal? AppliedRate,
    long? OriginMovementId,
    string? Observation,
    Guid? CreatedBy,
    DateTime CreatedAt);

public sealed record MemberKardexResponse(
    Guid MemberId,
    Guid AffiliationId,
    string FiscalYearCode,
    KardexSummaryDto Summary,
    IReadOnlyList<KardexMovementItemDto> Items,
    int PageSize,
    string? NextPageToken,
    bool HasMore);

public sealed record MonthlySummaryItemDto(
    int Year,
    int Month,
    int ContributingMembersCount,
    int PausedMembersCount,
    decimal TotalContributionsAmount,
    int ReversalsCount,
    decimal TotalReversalsAmount,
    decimal TotalWithdrawalsAmount,
    decimal TotalInterestAmount);

public sealed record MonthlySummaryResponse(
    long FiscalYearId,
    string FiscalYearCode,
    IReadOnlyList<MonthlySummaryItemDto> Months);
