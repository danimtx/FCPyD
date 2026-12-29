using Fcpyd.Domain.Enums;
using Fcpyd.Domain.Errors;
using Fcpyd.Domain.Exceptions;
using Fcpyd.Domain.ValueObjects;

namespace Fcpyd.Domain.Entities;

/// <summary>
/// Ciclo de afiliación de un socio (1ª, 2ª afiliación o recuperación) con control de carencia y saldo.
/// </summary>
public sealed class Affiliation
{
    public const int GraceContributionsThreshold = 3;

    public Guid Id { get; private set; }
    public Guid MemberId { get; private set; }
    public int AffiliationNumber { get; private set; }
    public int JoinYear { get; private set; }
    public int JoinMonth { get; private set; }
    public AffiliationStatus Status { get; private set; }
    public bool GracePeriodCompleted { get; private set; }
    public int GraceContributionsCount { get; private set; }
    public decimal GraceContributionsAmount { get; private set; }
    public decimal? FinalWithdrawalAmount { get; private set; }
    public DateTime? FinalWithdrawalDateUtc { get; private set; }
    public decimal CurrentBalance { get; private set; }
    public Guid? CreatedBy { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    private Affiliation() { }

    /// <summary>Crea una nueva afiliación activa con el depósito inicial contabilizado como aporte 1/3 de carencia.</summary>
    public static Affiliation CreateNew(
        Guid memberId,
        int affiliationNumber,
        int joinYear,
        int joinMonth,
        decimal initialDepositAmount,
        Guid? createdBy,
        DateTime nowUtc)
    {
        var roundedDeposit = Money.Round(initialDepositAmount);
        if (roundedDeposit <= 0.00m)
        {
            throw new DomainException(
                ErrorCatalog.Common.ValidationFailed,
                validationErrors: new Dictionary<string, string[]>
                {
                    ["initialDepositAmount"] = ["El depósito inicial debe ser mayor a Bs. 0.00."]
                });
        }

        return new Affiliation
        {
            Id = Guid.CreateVersion7(),
            MemberId = memberId,
            AffiliationNumber = affiliationNumber,
            JoinYear = joinYear,
            JoinMonth = joinMonth,
            Status = AffiliationStatus.ACTIVA,
            GracePeriodCompleted = false,
            GraceContributionsCount = 1,
            GraceContributionsAmount = roundedDeposit,
            FinalWithdrawalAmount = null,
            FinalWithdrawalDateUtc = null,
            CurrentBalance = roundedDeposit,
            CreatedBy = createdBy,
            CreatedAtUtc = nowUtc
        };
    }

    /// <summary>Aplica un aporte manual excepcional actualizando saldo y carencia (solo suma monto en los 3 primeros).</summary>
    public (decimal PreviousBalance, decimal ResultingBalance) ApplyManualContribution(decimal amount)
    {
        EnsureActive();
        var rounded = Money.Round(amount);
        if (rounded < Member.MinimumMonthlyFee)
        {
            throw new DomainException(
                ErrorCatalog.Common.ValidationFailed,
                validationErrors: new Dictionary<string, string[]>
                {
                    ["amount"] = [$"El monto del aporte debe ser al menos Bs. {Member.MinimumMonthlyFee:F2}."]
                });
        }

        var previous = CurrentBalance;
        CurrentBalance = Money.Round(CurrentBalance + rounded);

        if (!GracePeriodCompleted)
        {
            GraceContributionsCount++;
            if (GraceContributionsCount <= GraceContributionsThreshold)
            {
                GraceContributionsAmount = Money.Round(GraceContributionsAmount + rounded);
            }
        }

        return (previous, CurrentBalance);
    }

    /// <summary>Aplica un retiro parcial estrictamente menor al saldo actual manteniendo la afiliación ACTIVA.</summary>
    public (decimal PreviousBalance, decimal ResultingBalance) ApplyPartialWithdrawal(decimal amount)
    {
        EnsureActive();
        var rounded = Money.Round(amount);
        if (rounded <= 0.00m)
        {
            throw new DomainException(
                ErrorCatalog.Common.ValidationFailed,
                validationErrors: new Dictionary<string, string[]>
                {
                    ["amount"] = ["El monto del retiro parcial debe ser mayor a Bs. 0.00."]
                });
        }

        if (rounded >= CurrentBalance)
        {
            throw new DomainException(ErrorCatalog.Kardex.PartialWithdrawalExceedsBalance);
        }

        var previous = CurrentBalance;
        CurrentBalance = Money.Round(CurrentBalance - rounded);
        return (previous, CurrentBalance);
    }

    /// <summary>Liquida el 100% del saldo actual sin interés proporcional y pasa a RETIRADA_RECUPERABLE.</summary>
    public (decimal LiquidatedAmount, decimal MinimumRecoveryAmount) ApplyFinalWithdrawal(DateTime nowUtc)
    {
        EnsureActive();
        if (CurrentBalance <= 0.00m)
        {
            throw new DomainException(
                ErrorCatalog.Kardex.InsufficientBalance,
                "La afiliación no tiene saldo disponible para procesar un retiro definitivo.");
        }

        var liquidated = Money.Round(CurrentBalance);
        var minRecovery = Money.Round(liquidated * 0.50m);

        Status = AffiliationStatus.RETIRADA_RECUPERABLE;
        FinalWithdrawalAmount = liquidated;
        FinalWithdrawalDateUtc = nowUtc;
        CurrentBalance = 0.00m;

        return (liquidated, minRecovery);
    }

    /// <summary>Reactiva la afiliación por recuperación (>= 50%) conservando antigüedad y carencia.</summary>
    public void Recover(decimal recoveryDepositAmount)
    {
        var rounded = Money.Round(recoveryDepositAmount);
        Status = AffiliationStatus.ACTIVA;
        CurrentBalance = rounded;
    }

    /// <summary>Cierra definitivamente la afiliación (irreversible al optar por nueva afiliación).</summary>
    public void ClosePermanently()
    {
        Status = AffiliationStatus.CERRADA_DEFINITIVAMENTE;
    }

    public bool IsRecoverable => Status == AffiliationStatus.RETIRADA_RECUPERABLE;

    private void EnsureActive()
    {
        if (Status != AffiliationStatus.ACTIVA)
        {
            throw new DomainException(ErrorCatalog.Members.NoActiveAffiliation);
        }
    }
}
