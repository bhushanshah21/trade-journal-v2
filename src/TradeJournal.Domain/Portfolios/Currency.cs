using System.Globalization;
using TradeJournal.Domain.Common;

namespace TradeJournal.Domain.Portfolios;

/// <summary>An ISO 4217 currency the app supports, with the number of decimal places its amounts may have.</summary>
public sealed record Currency
{
    private static readonly Dictionary<string, Currency> ByCode = new Currency[]
    {
        new("USD", 2),
        new("EUR", 2),
        new("GBP", 2),
        new("INR", 2),
        new("CAD", 2),
        new("AUD", 2),
        new("JPY", 0),
        new("CHF", 2),
        new("HKD", 2),
        new("SGD", 2),
    }.ToDictionary(c => c.Code, StringComparer.Ordinal);

    private Currency(string code, int minorUnits)
    {
        Code = code;
        MinorUnits = minorUnits;
    }

    public static Currency Default => ByCode["USD"];

    /// <summary>The supported currencies, in display order.</summary>
    public static IReadOnlyList<Currency> Supported { get; } = [.. ByCode.Values];

    /// <summary>Three uppercase letters, for example USD.</summary>
    public string Code { get; }

    /// <summary>Decimal places an amount may have: 2 for most currencies, 0 for JPY.</summary>
    public int MinorUnits { get; }

    /// <summary>The supported currency for <paramref name="code"/> (case and surrounding spaces ignored).</summary>
    /// <exception cref="DomainException">The code is empty, malformed or not supported.</exception>
    public static Currency FromCode(string? code) =>
        TryFromCode(code, out var currency)
            ? currency
            : throw new DomainException($"'{code}' is not a supported currency.");

    public static bool TryFromCode(string? code, out Currency currency)
    {
        var normalized = code?.Trim().ToUpperInvariant();
        if (normalized is { Length: 3 } && ByCode.TryGetValue(normalized, out var found))
        {
            currency = found;
            return true;
        }

        currency = Default;
        return false;
    }

    /// <summary>True when <paramref name="amount"/> has no more decimal places than this currency allows.</summary>
    public bool AllowsDecimalPlacesOf(decimal amount) => decimal.Round(amount, MinorUnits) == amount;

    public override string ToString() => Code;

    /// <summary>A user-facing description of the decimal rule, for messages.</summary>
    public string DecimalPlacesRule() =>
        MinorUnits == 0
            ? $"{Code} amounts can't have decimal places."
            : string.Create(CultureInfo.InvariantCulture, $"{Code} amounts can't have more than {MinorUnits} decimal places.");
}
