using Fcpyd.Domain.Errors;
using Fcpyd.Domain.Exceptions;
using Fcpyd.Domain.ValueObjects;

namespace Fcpyd.Domain.Entities;

/// <summary>
/// Entidad Socio del FCPyD con datos personales cifrados (AES-256-GCM) y cuota mensual vigente.
/// </summary>
public sealed class Member
{
    public const decimal MinimumMonthlyFee = 100.00m;
    public const decimal DefaultInitialDeposit = 150.00m;

    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public string CiEncrypted { get; private set; } = string.Empty;
    public string? ComplementEncrypted { get; private set; }
    public string CiHash { get; private set; } = string.Empty;
    public string FirstNameEncrypted { get; private set; } = string.Empty;
    public string LastNameEncrypted { get; private set; } = string.Empty;
    public string? PhoneEncrypted { get; private set; }
    public decimal MonthlyFee { get; private set; }
    public Guid? CreatedBy { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }

    private Member() { }

    /// <summary>Crea un socio validando la cuota mínima obligatoria (>= Bs. 100.00).</summary>
    public static Member Create(
        Guid userId,
        string ciEncrypted,
        string? complementEncrypted,
        string ciHash,
        string firstNameEncrypted,
        string lastNameEncrypted,
        string? phoneEncrypted,
        decimal monthlyFee,
        Guid? createdBy,
        DateTime nowUtc)
    {
        var roundedFee = Money.Round(monthlyFee);
        if (roundedFee < MinimumMonthlyFee)
        {
            throw new DomainException(
                ErrorCatalog.Common.ValidationFailed,
                validationErrors: new Dictionary<string, string[]>
                {
                    ["monthlyFee"] = [$"La cuota mensual mínima permitida es Bs. {MinimumMonthlyFee:F2}."]
                });
        }

        return new Member
        {
            Id = Guid.CreateVersion7(),
            UserId = userId,
            CiEncrypted = ciEncrypted,
            ComplementEncrypted = complementEncrypted,
            CiHash = ciHash,
            FirstNameEncrypted = firstNameEncrypted,
            LastNameEncrypted = lastNameEncrypted,
            PhoneEncrypted = phoneEncrypted,
            MonthlyFee = roundedFee,
            CreatedBy = createdBy,
            CreatedAtUtc = nowUtc,
            UpdatedAtUtc = nowUtc
        };
    }

    public void UpdatePersonalData(
        string firstNameEncrypted,
        string lastNameEncrypted,
        string? phoneEncrypted,
        DateTime nowUtc)
    {
        FirstNameEncrypted = firstNameEncrypted;
        LastNameEncrypted = lastNameEncrypted;
        PhoneEncrypted = phoneEncrypted;
        UpdatedAtUtc = nowUtc;
    }

    public void UpdatePhone(string phoneEncrypted, DateTime nowUtc)
    {
        PhoneEncrypted = phoneEncrypted;
        UpdatedAtUtc = nowUtc;
    }

    public void UpdateIdentity(string ciEncrypted, string? complementEncrypted, string ciHash, DateTime nowUtc)
    {
        CiEncrypted = ciEncrypted;
        ComplementEncrypted = complementEncrypted;
        CiHash = ciHash;
        UpdatedAtUtc = nowUtc;
    }

    public void UpdateMonthlyFee(decimal newMonthlyFee, DateTime nowUtc)
    {
        var roundedFee = Money.Round(newMonthlyFee);
        if (roundedFee < MinimumMonthlyFee)
        {
            throw new DomainException(
                ErrorCatalog.Common.ValidationFailed,
                validationErrors: new Dictionary<string, string[]>
                {
                    ["monthlyFee"] = [$"La cuota mensual mínima permitida es Bs. {MinimumMonthlyFee:F2}."]
                });
        }

        MonthlyFee = roundedFee;
        UpdatedAtUtc = nowUtc;
    }
}
