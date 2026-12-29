using Fcpyd.Domain.Errors;
using Fcpyd.Domain.Exceptions;

namespace Fcpyd.Domain.ValueObjects;

/// <summary>
/// Representa un periodo contable (año y mes) utilizado en pausas de aportes automáticos.
/// </summary>
public sealed record PausePeriod(int Year, int Month) : IComparable<PausePeriod>
{
    /// <summary>Crea y valida un periodo año/mes válido.</summary>
    public static PausePeriod Create(int year, int month)
    {
        if (year < 2000 || year > 2100 || month < 1 || month > 12)
        {
            throw new DomainException(
                ErrorCatalog.Common.ValidationFailed,
                validationErrors: new Dictionary<string, string[]>
                {
                    ["periods"] = ["Cada periodo debe tener un año válido (2000–2100) y un mes entre 1 y 12."]
                });
        }

        return new PausePeriod(year, month);
    }

    public int CompareTo(PausePeriod? other)
    {
        if (other is null) return 1;
        var yearCmp = Year.CompareTo(other.Year);
        return yearCmp != 0 ? yearCmp : Month.CompareTo(other.Month);
    }
}
