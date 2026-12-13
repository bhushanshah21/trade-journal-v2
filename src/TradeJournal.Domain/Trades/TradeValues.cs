using System.Globalization;
using System.Text.RegularExpressions;
using TradeJournal.Domain.Common;

namespace TradeJournal.Domain.Trades;

/// <summary>A ticker symbol: trimmed, upper-cased, 1 to 12 letters, digits, '.' or '-' (for example BRK.B).</summary>
public sealed partial record Symbol
{
    public const int MaxLength = 12;

    private Symbol(string value) => Value = value;

    public string Value { get; }

    public static Symbol Create(string? value) =>
        Check(value) is { } error ? throw new DomainException(error) : new Symbol(Normalize(value));

    /// <returns>A user-facing message, or null when the symbol is valid.</returns>
    public static string? Check(string? value)
    {
        var normalized = Normalize(value);
        if (normalized.Length == 0)
        {
            return "Symbol is required.";
        }

        if (normalized.Length > MaxLength)
        {
            return $"Symbol can't be longer than {MaxLength} characters.";
        }

        return Pattern().IsMatch(normalized) ? null : "Symbol can only have letters, digits, '.' and '-'.";
    }

    public static string Normalize(string? value) => (value ?? string.Empty).Trim().ToUpperInvariant();

    public override string ToString() => Value;

    [GeneratedRegex("^[A-Z0-9.-]+$", RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();
}

/// <summary>A share quantity: more than 0, at most 1,000,000,000, up to 4 decimal places (fractional shares).</summary>
public sealed record Quantity
{
    public const decimal Max = 1_000_000_000m;
    public const int DecimalPlaces = 4;

    private Quantity(decimal value) => Value = value;

    public decimal Value { get; }

    public static Quantity Create(decimal value) =>
        Check(value) is { } error ? throw new DomainException(error) : new Quantity(value);

    public static string? Check(decimal value)
    {
        if (value <= 0)
        {
            return "Quantity must be more than 0.";
        }

        if (value > Max)
        {
            return string.Create(CultureInfo.InvariantCulture, $"Quantity can't be more than {Max:N0}.");
        }

        return TradeNumbers.HasAtMostDecimals(value, DecimalPlaces) ? null : $"Quantity can't have more than {DecimalPlaces} decimal places.";
    }

    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}

/// <summary>A price: more than 0, at most 10,000,000, up to 4 decimal places (sub-penny).</summary>
public sealed record Price
{
    public const decimal Max = 10_000_000m;
    public const int DecimalPlaces = 4;

    private Price(decimal value) => Value = value;

    public decimal Value { get; }

    public static Price Create(decimal value) =>
        Check(value) is { } error ? throw new DomainException(error) : new Price(value);

    public static Price? CreateOptional(decimal? value) => value is { } v ? Create(v) : null;

    public static string? Check(decimal value, string label = "Price")
    {
        if (value <= 0)
        {
            return $"{label} must be more than 0.";
        }

        if (value > Max)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{label} can't be more than {Max:N0}.");
        }

        return TradeNumbers.HasAtMostDecimals(value, DecimalPlaces) ? null : $"{label} can't have more than {DecimalPlaces} decimal places.";
    }

    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}

/// <summary>The % of the position to exit at a target: more than 0, at most 100, up to 2 decimal places.</summary>
public sealed record TargetPercent
{
    public const int DecimalPlaces = 2;

    private TargetPercent(decimal value) => Value = value;

    public decimal Value { get; }

    public static TargetPercent Create(decimal value) =>
        Check(value) is { } error ? throw new DomainException(error) : new TargetPercent(value);

    public static string? Check(decimal value)
    {
        if (value <= 0)
        {
            return "Target % must be more than 0.";
        }

        if (value > 100)
        {
            return "Target % can't be more than 100.";
        }

        return TradeNumbers.HasAtMostDecimals(value, DecimalPlaces) ? null : $"Target % can't have more than {DecimalPlaces} decimal places.";
    }

    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}

/// <summary>A 1 to 5 rating of how the trade was handled.</summary>
public sealed record Rating
{
    public const int Min = 1;
    public const int Max = 5;

    private Rating(int value) => Value = value;

    public int Value { get; }

    public static Rating Create(int value) =>
        Check(value) is { } error ? throw new DomainException(error) : new Rating(value);

    public static Rating? CreateOptional(int? value) => value is { } v ? Create(v) : null;

    public static string? Check(int value) =>
        value is >= Min and <= Max ? null : $"Rating must be between {Min} and {Max}.";

    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}

/// <summary>Fees on a fill: 0 or more, at most 1,000,000,000, up to 4 decimal places (the currency's places are checked by the caller).</summary>
public static class Fees
{
    public const decimal Max = 1_000_000_000m;
    public const int DecimalPlaces = 4;

    public static string? Check(decimal value)
    {
        if (value < 0)
        {
            return "Fees can't be negative.";
        }

        if (value > Max)
        {
            return string.Create(CultureInfo.InvariantCulture, $"Fees can't be more than {Max:N0}.");
        }

        return TradeNumbers.HasAtMostDecimals(value, DecimalPlaces) ? null : $"Fees can't have more than {DecimalPlaces} decimal places.";
    }
}

/// <summary>An exit entered as a % of the open position: 1 to 100 with up to 2 decimal places, where 100 closes it.</summary>
public static class ExitPercent
{
    public const decimal Min = 1m;
    public const decimal Max = 100m;
    public const int DecimalPlaces = 2;

    public static string? Check(decimal value)
    {
        if (value < Min || value > Max)
        {
            return "% of the open position must be between 1 and 100.";
        }

        return TradeNumbers.HasAtMostDecimals(value, DecimalPlaces) ? null : "% of the open position can't have more than 2 decimal places.";
    }
}

/// <summary>Free-text trade fields.</summary>
public static class TradeText
{
    public const int SetupMaxLength = 100;
    public const int NotesMaxLength = 4000;

    public static string? CheckSetup(string? value) =>
        Clean(value)?.Length > SetupMaxLength ? $"Setup can't be longer than {SetupMaxLength} characters." : null;

    public static string? CheckNotes(string? value) =>
        Clean(value)?.Length > NotesMaxLength ? $"Notes can't be longer than {NotesMaxLength} characters." : null;

    /// <summary>Trimmed; empty becomes null.</summary>
    public static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

internal static class TradeNumbers
{
    public static bool HasAtMostDecimals(decimal value, int places) => decimal.Round(value, places) == value;
}
