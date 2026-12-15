using System.Globalization;
using TradeJournal.Domain.Common;

namespace TradeJournal.Domain.Trades;

/// <summary>An option's strike price. Follows the <see cref="Price"/> rules: more than 0, at most 10,000,000, up to 4 decimal places.</summary>
public sealed record Strike
{
    public const string Label = "Strike";

    private Strike(decimal value) => Value = value;

    public decimal Value { get; }

    public static Strike Create(decimal value) =>
        Check(value) is { } error ? throw new DomainException(error) : new Strike(value);

    /// <returns>A user-facing message, or null when the strike is valid.</returns>
    public static string? Check(decimal value) => Price.Check(value, Label);

    public override string ToString() => Value.ToString("0.####", CultureInfo.InvariantCulture);
}

/// <summary>How many shares one contract controls: a whole number from 1 to 10,000, usually 100. Stocks use 1.</summary>
public sealed record ContractMultiplier
{
    public const int Min = 1;
    public const int Max = 10_000;
    public const int Default = 100;

    /// <summary>The multiplier every stock trade has, so one calculator handles both instruments.</summary>
    public const int Stock = 1;

    private ContractMultiplier(int value) => Value = value;

    public int Value { get; }

    public static ContractMultiplier Create(int value) =>
        Check(value) is { } error ? throw new DomainException(error) : new ContractMultiplier(value);

    public static string? Check(int value) =>
        value is >= Min and <= Max ? null : "Multiplier must be a whole number from 1 to 10,000.";

    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}

/// <summary>A number of option contracts: a whole number, at least 1, at most 1,000,000.</summary>
public sealed record ContractQuantity
{
    public const decimal Max = 1_000_000m;
    public const string WholeNumberMessage = "Contracts must be a whole number.";
    public const string LessThanOneMessage = "That's less than one contract.";

    private ContractQuantity(decimal value) => Value = value;

    public decimal Value { get; }

    public static ContractQuantity Create(decimal value) =>
        Check(value) is { } error ? throw new DomainException(error) : new ContractQuantity(value);

    /// <returns>A user-facing message, or null when the number of contracts is valid.</returns>
    public static string? Check(decimal value)
    {
        if (decimal.Truncate(value) != value)
        {
            return WholeNumberMessage;
        }

        if (value < 1m)
        {
            return "Contracts must be at least 1.";
        }

        return value > Max ? string.Create(CultureInfo.InvariantCulture, $"Contracts can't be more than {Max:N0}.") : null;
    }

    public override string ToString() => Value.ToString("0", CultureInfo.InvariantCulture);
}

/// <summary>
/// An option's expiration: a calendar date in New York, from 2000-01-01 to 10 years after today. It can be in the past, so
/// old trades can be logged. The option is live until the end of that date in New York.
/// </summary>
public sealed record OptionExpiration
{
    public const int MaxYearsAhead = 10;

    public static readonly DateOnly Min = new(2000, 1, 1);

    /// <summary>US-listed options stop trading at 4:00 PM New York time on the expiration date.</summary>
    public static readonly TimeOnly MarketClose = new(16, 0);

    private OptionExpiration(DateOnly value) => Value = value;

    public DateOnly Value { get; }

    /// <summary>The date as shown in labels and messages, for example "15 Jan 2027".</summary>
    public string Text => Format(Value);

    /// <summary>The end of the expiration date in New York (midnight starting the next day), in UTC. No fill can be at or after it.</summary>
    public DateTimeOffset EndUtc => NewYorkToUtc(Value.AddDays(1), TimeOnly.MinValue);

    /// <summary>4:00 PM New York on the expiration date, in UTC: when an option that expires worthless is closed.</summary>
    public DateTimeOffset MarketCloseUtc => NewYorkToUtc(Value, MarketClose);

    /// <summary>
    /// When an expiry fill is dated: 4:00 PM New York on the expiration date, or the last existing fill's time if that is
    /// later (fills are accepted until midnight New York), so the expiry fill always replays last.
    /// </summary>
    /// <param name="lastFillUtc">The latest ExecutedAtUtc among the trade's fills, or null when it has none.</param>
    public DateTimeOffset ExpiryFillTimeUtc(DateTimeOffset? lastFillUtc) =>
        lastFillUtc is { } last && last > MarketCloseUtc ? last : MarketCloseUtc;

    public static OptionExpiration Create(DateOnly value, DateTimeOffset nowUtc) =>
        Check(value, nowUtc) is { } error ? throw new DomainException(error) : new OptionExpiration(value);

    /// <summary>Rebuilds an expiration that was valid when it was saved, without the "10 years from today" check.</summary>
    public static OptionExpiration FromStored(DateOnly value) => new(value);

    /// <returns>A user-facing message, or null when the date is in range.</returns>
    public static string? Check(DateOnly value, DateTimeOffset nowUtc)
    {
        if (value < Min)
        {
            return $"Expiration can't be before {Format(Min)}.";
        }

        return value > LatestAllowed(nowUtc) ? $"Expiration can't be more than {MaxYearsAhead} years from today." : null;
    }

    /// <summary>The latest expiration accepted today: 10 years after today's New York date.</summary>
    public static DateOnly LatestAllowed(DateTimeOffset nowUtc) => TradeStyleRule.MarketDate(nowUtc).AddYears(MaxYearsAhead);

    public static string Format(DateOnly date) => date.ToString("d MMM yyyy", CultureInfo.InvariantCulture);

    public override string ToString() => Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static DateTimeOffset NewYorkToUtc(DateOnly date, TimeOnly time) =>
        new(TimeZoneInfo.ConvertTimeToUtc(date.ToDateTime(time, DateTimeKind.Unspecified), TradeStyleRule.MarketTimeZone), TimeSpan.Zero);
}

/// <summary>The contract of a single-leg option trade: call or put, strike, expiration and multiplier.</summary>
public sealed record OptionContract(OptionType Type, Strike Strike, OptionExpiration Expiration, ContractMultiplier Multiplier)
{
    /// <summary>The contract as one label, for example <c>AAPL 15 Jan 2027 200 C</c>.</summary>
    public string Label(Symbol symbol)
    {
        ArgumentNullException.ThrowIfNull(symbol);
        return FormatLabel(symbol.Value, Type, Strike.Value, Expiration.Value);
    }

    /// <summary>The label from stored values, for example <c>AAPL 15 Jan 2027 200 C</c>.</summary>
    public static string FormatLabel(string symbol, OptionType type, decimal strike, DateOnly expiration) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"{symbol} {OptionExpiration.Format(expiration)} {strike.ToString("0.####", CultureInfo.InvariantCulture)} {(type == OptionType.Call ? "C" : "P")}");
}
