namespace TradeJournal.Domain.Trades;

/// <summary>
/// The automatic Day or Swing label: a trade that closes on a later calendar date in New York than it opened is a
/// swing trade; anything else is a day trade. Only applied while the user hasn't set the style by hand.
/// </summary>
public static class TradeStyleRule
{
    public const string MarketTimeZoneId = "America/New_York";

    private static readonly Lazy<TimeZoneInfo> MarketZone = new(() => TimeZoneInfo.FindSystemTimeZoneById(MarketTimeZoneId));

    public static TimeZoneInfo MarketTimeZone => MarketZone.Value;

    public static DateOnly MarketDate(DateTimeOffset utc) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utc, MarketTimeZone).DateTime);

    public static TradeStyle Automatic(DateTimeOffset? openedAtUtc, DateTimeOffset? closedAtUtc) =>
        openedAtUtc is { } opened && closedAtUtc is { } closed && MarketDate(closed) != MarketDate(opened)
            ? TradeStyle.Swing
            : TradeStyle.Day;
}
