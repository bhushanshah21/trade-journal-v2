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

    /// <summary>
    /// The style to show now. A style the user set by hand, and the stored style of a planned or closed trade, are shown as
    /// they are. An open trade the user never styled reflects its holding so far: Swing once today's New York date is later
    /// than the New York date it opened, otherwise Day. Worked out on read and never stored, so reading writes nothing; the
    /// stored style still turns Swing when the trade closes on a later date (<see cref="Automatic"/>).
    /// </summary>
    public static TradeStyle Effective(TradeStyle stored, bool setByUser, DateTimeOffset? openedAtUtc, DateTimeOffset? closedAtUtc, DateTimeOffset nowUtc) =>
        !setByUser && openedAtUtc is { } opened && closedAtUtc is null && MarketDate(nowUtc) > MarketDate(opened)
            ? TradeStyle.Swing
            : stored;

    /// <summary>The start of today in New York, in UTC: an open trade opened before it has been held overnight.</summary>
    public static DateTimeOffset StartOfMarketDayUtc(DateTimeOffset nowUtc)
    {
        var date = MarketDate(nowUtc).ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(date, MarketTimeZone), TimeSpan.Zero);
    }
}
