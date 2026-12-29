namespace Fcpyd.Domain.Entities;

/// <summary>
/// Gestión anual contable (ciclo Junio–Mayo) con tasas y configuración del Worker.
/// </summary>
public sealed class FiscalYear
{
    public long Id { get; private set; }
    public string Code { get; private set; } = string.Empty;
    public DateOnly StartDate { get; private set; }
    public DateOnly EndDate { get; private set; }
    public decimal AnnualInterestRate { get; private set; }
    public decimal SurplusFactor { get; private set; }
    public int MonthlyContributionDay { get; private set; }
    public int QuarterlyInterestDay { get; private set; }
    public bool IsAnnualCloseAutomatic { get; private set; }
    public int? AnnualCloseDay { get; private set; }
    public Guid? CloseRequestedBy { get; private set; }
    public DateTime? CloseRequestedAtUtc { get; private set; }
    public bool CertificateRequiresMemberSignature { get; private set; }
    public bool IsClosed { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    private FiscalYear() { }

    /// <summary>Constructor para pruebas unitarias y seeding.</summary>
    public static FiscalYear Create(
        long id,
        string code,
        DateOnly startDate,
        DateOnly endDate,
        decimal annualInterestRate = 4.0000m,
        decimal surplusFactor = 1.10000000m,
        bool isClosed = false,
        bool certificateRequiresMemberSignature = false)
    {
        return new FiscalYear
        {
            Id = id,
            Code = code,
            StartDate = startDate,
            EndDate = endDate,
            AnnualInterestRate = annualInterestRate,
            SurplusFactor = surplusFactor,
            MonthlyContributionDay = 25,
            QuarterlyInterestDay = 28,
            IsAnnualCloseAutomatic = false,
            CertificateRequiresMemberSignature = certificateRequiresMemberSignature,
            IsClosed = isClosed,
            CreatedAtUtc = DateTime.UtcNow
        };
    }

    /// <summary>Verifica si el periodo (year, month) pertenece al rango de fechas de esta gestión.</summary>
    public bool ContainsPeriod(int year, int month)
    {
        if (month < 1 || month > 12) return false;
        var periodStart = new DateOnly(year, month, 1);
        var fiscalStartMonth = new DateOnly(StartDate.Year, StartDate.Month, 1);
        var fiscalEndMonth = new DateOnly(EndDate.Year, EndDate.Month, 1);
        return periodStart >= fiscalStartMonth && periodStart <= fiscalEndMonth;
    }
}
