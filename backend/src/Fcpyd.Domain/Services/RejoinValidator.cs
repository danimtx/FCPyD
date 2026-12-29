using Fcpyd.Domain.Entities;
using Fcpyd.Domain.Enums;
using Fcpyd.Domain.Errors;
using Fcpyd.Domain.Exceptions;
using Fcpyd.Domain.ValueObjects;

namespace Fcpyd.Domain.Services;

/// <summary>
/// Servicio de dominio que valida las reglas de reingreso de un socio retirado:
/// - RECOVERY: exige afiliación RETIRADA_RECUPERABLE y depósito >= 50% del retiro definitivo.
/// - NEW_AFFILIATION: permite abrir nuevo ciclo cerrando el anterior definitivamente.
/// </summary>
public static class RejoinValidator
{
    public static void Validate(
        IReadOnlyCollection<Affiliation> affiliations,
        RejoinMode mode,
        decimal initialDepositAmount,
        decimal monthlyFee)
    {
        if (affiliations.Any(a => a.Status == AffiliationStatus.ACTIVA))
        {
            throw new DomainException(ErrorCatalog.Members.AlreadyActive);
        }

        var errors = new Dictionary<string, string[]>();
        var roundedDeposit = Money.Round(initialDepositAmount);
        var roundedFee = Money.Round(monthlyFee);

        if (roundedDeposit <= 0.00m)
        {
            errors["initialDepositAmount"] = ["El depósito inicial debe ser mayor a Bs. 0.00."];
        }

        if (roundedFee < Member.MinimumMonthlyFee)
        {
            errors["monthlyFee"] = [$"La cuota mensual mínima permitida es Bs. {Member.MinimumMonthlyFee:F2}."];
        }

        if (errors.Count > 0)
        {
            throw new DomainException(ErrorCatalog.Common.ValidationFailed, validationErrors: errors);
        }

        var latest = affiliations
            .OrderByDescending(a => a.AffiliationNumber)
            .FirstOrDefault();

        if (mode == RejoinMode.RECOVERY)
        {
            if (latest is null || latest.Status != AffiliationStatus.RETIRADA_RECUPERABLE)
            {
                throw new DomainException(ErrorCatalog.Members.AffiliationNotRecoverable);
            }

            var withdrawnAmount = latest.FinalWithdrawalAmount ?? 0.00m;
            var minimumRequired = Money.Round(withdrawnAmount * 0.50m);
            if (roundedDeposit < minimumRequired)
            {
                throw new DomainException(
                    ErrorCatalog.Members.InsufficientRejoinAmount,
                    $"El depósito inicial para recuperar la cuenta debe ser al menos Bs. {minimumRequired:F2} (50% del monto retirado).");
            }
        }
    }
}
