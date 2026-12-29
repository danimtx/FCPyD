namespace Fcpyd.Domain.ValueObjects;

/// <summary>
/// Value Object monetario en Bolivianos (Bs.) con precisión estricta de 2 decimales
/// y redondeo contable MidpointRounding.AwayFromZero.
/// </summary>
public readonly record struct Money : IComparable<Money>
{
    public static readonly Money Zero = new(0.00m);

    public decimal Amount { get; }

    private Money(decimal amount)
    {
        Amount = Math.Round(amount, 2, MidpointRounding.AwayFromZero);
    }

    /// <summary>Crea un monto redondeado a 2 decimales con MidpointRounding.AwayFromZero.</summary>
    public static Money From(decimal amount) => new(amount);

    /// <summary>Redondea cualquier decimal a 2 decimales con MidpointRounding.AwayFromZero.</summary>
    public static decimal Round(decimal amount) => Math.Round(amount, 2, MidpointRounding.AwayFromZero);

    public Money Add(Money other) => new(Amount + other.Amount);
    public Money Subtract(Money other) => new(Amount - other.Amount);
    public Money Negate() => new(-Amount);
    public Money Multiply(decimal factor) => new(Amount * factor);

    public static Money operator +(Money a, Money b) => a.Add(b);
    public static Money operator -(Money a, Money b) => a.Subtract(b);
    public static Money operator -(Money a) => a.Negate();
    public static bool operator <(Money a, Money b) => a.Amount < b.Amount;
    public static bool operator >(Money a, Money b) => a.Amount > b.Amount;
    public static bool operator <=(Money a, Money b) => a.Amount <= b.Amount;
    public static bool operator >=(Money a, Money b) => a.Amount >= b.Amount;

    public int CompareTo(Money other) => Amount.CompareTo(other.Amount);
    public override string ToString() => Amount.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
}
