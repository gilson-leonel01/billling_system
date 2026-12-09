using System.Text.RegularExpressions;

namespace Billing.Domain.ValueObjects;

/// <summary>Exact money: decimal, rounded half-away-from-zero to 2 places at construction.</summary>
public sealed record Money
{
    public decimal Amount { get; }
    public string Currency { get; }
    public Money(decimal amount, string currency)
    {
        if (string.IsNullOrWhiteSpace(currency) || !Regex.IsMatch(currency, "^[A-Z]{3}$")) throw new ArgumentException("Invalid currency");
        Amount = Math.Round(amount, 2, MidpointRounding.AwayFromZero);
        Currency = currency;
    }
    public static Money Zero(string c) => new(0, c);
    public Money Add(Money o) { Same(o); return new(Amount + o.Amount, Currency); }
    public Money Subtract(Money o) { Same(o); return new(Amount - o.Amount, Currency); }
    public Money Multiply(decimal f) => new(Amount * f, Currency);
    public bool IsNegative => Amount < 0;
    private void Same(Money o) { if (o.Currency != Currency) throw new ArgumentException("Currency mismatch"); }
}

public sealed record TaxId
{
    public string Value { get; }
    public TaxId(string value)
    {
        var v = (value ?? "").Trim().ToUpperInvariant();
        if (!Regex.IsMatch(v, "^[A-Z0-9]{6,20}$")) throw new ArgumentException("Invalid tax id");
        Value = v;
    }
}

public sealed record Email
{
    public string Value { get; }
    public Email(string value)
    {
        var v = (value ?? "").Trim().ToLowerInvariant();
        if (!Regex.IsMatch(v, @"^[^@\s]+@[^@\s]+\.[^@\s]+$")) throw new ArgumentException("Invalid email");
        Value = v;
    }
}

public sealed record Address(string Line1, string? Line2, string City, string Country)
{
    public Address Validate()
    {
        if (string.IsNullOrWhiteSpace(Line1) || string.IsNullOrWhiteSpace(City) || string.IsNullOrWhiteSpace(Country)) throw new ArgumentException("Incomplete address");
        return this;
    }
}

/// <summary>"FT 2026/000123" — series + year + gapless sequence.</summary>
public sealed record InvoiceNumber(string Series, int Year, long Sequence)
{
    public override string ToString() => $"{Series} {Year}/{Sequence:D6}";
}
