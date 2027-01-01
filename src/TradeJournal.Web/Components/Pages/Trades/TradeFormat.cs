using System.Globalization;
using MudBlazor;
using TradeJournal.Domain.Portfolios;
using TradeJournal.Domain.Trades;

namespace TradeJournal.Web.Components.Pages.Trades;

/// <summary>How trade figures are shown. Money the server withheld shows as "Hidden"; a figure that can't be worked out yet shows as a dash.</summary>
public static class TradeFormat
{
    public const string Hidden = "Hidden";

    public const string None = "—";

    public const string NoStop = "No stop";

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    /// <summary>A money amount in the currency's decimal places; "Hidden" when amounts are hidden and the server sent none.</summary>
    public static string Money(decimal? amount, string currencyCode, bool amountsHidden)
    {
        if (amount is not { } value)
        {
            return amountsHidden ? Hidden : None;
        }

        var places = Currency.TryFromCode(currencyCode, out var currency) ? currency.MinorUnits : 2;
        return value.ToString("N" + places.ToString(Invariant), Invariant);
    }

    /// <summary>A share count; "Hidden" when amounts are hidden and the server sent none.</summary>
    public static string Shares(decimal? quantity, bool amountsHidden) =>
        quantity is { } q ? q.ToString("#,0.####", Invariant) : amountsHidden ? Hidden : None;

    /// <summary>A price the user typed (fill, stop, target, planned entry): as typed, 2 to 4 places.</summary>
    public static string Price(decimal? price) => price is { } p ? p.ToString("#,0.00##", Invariant) : None;

    /// <summary>A worked-out price such as an average entry: 2 places, or up to 4 below 1.00 so cheap premiums keep their detail.</summary>
    public static string Average(decimal? price) => price switch
    {
        null => None,
        { } p when Math.Abs(p) < 1m => decimal.Round(p, 4, MidpointRounding.AwayFromZero).ToString("#,0.00##", Invariant),
        { } p => decimal.Round(p, 2, MidpointRounding.AwayFromZero).ToString("#,0.00", Invariant),
    };

    /// <summary>A money amount with its currency code, for example "USD 1,234.50", for pages that show more than one trade; "Hidden" (never with a code) when the server withheld it.</summary>
    public static string MoneyWithCode(decimal? amount, string currencyCode, bool amountsHidden) =>
        amount is null ? Money(null, currencyCode, amountsHidden) : $"{currencyCode} {Money(amount, currencyCode, amountsHidden)}";

    public static string Percent(decimal? percent) => percent is { } p ? p.ToString("0.00", Invariant) + "%" : None;

    /// <summary>An R multiple to two places, such as "2.02R" or "0.00R", or "No stop" when the trade has no stop to measure risk against.</summary>
    public static string R(decimal? r, bool hasStop) => r is { } v ? FormatR(v) : hasStop ? None : NoStop;

    /// <summary>The one R format: two places and an R, for example "-1.35R".</summary>
    public static string FormatR(decimal r) => decimal.Round(r, 2, MidpointRounding.AwayFromZero).ToString("0.00", Invariant) + "R";

    /// <summary>Risk % needs a stop too.</summary>
    public static string RiskPercent(decimal? percent, bool hasStop) => percent is not null ? Percent(percent) : hasStop ? None : NoStop;

    public static string Holding(TimeSpan? span)
    {
        if (span is not { } s)
        {
            return None;
        }

        if (s.TotalDays >= 1)
        {
            return string.Create(Invariant, $"{(int)s.TotalDays}d {s.Hours}h");
        }

        return s.TotalHours >= 1 ? string.Create(Invariant, $"{(int)s.TotalHours}h {s.Minutes}m") : string.Create(Invariant, $"{Math.Max(0, (int)s.TotalMinutes)}m");
    }

    /// <summary>Days to expiration, or a dash for a stock.</summary>
    public static string Days(int? days) => days is { } d ? d.ToString(Invariant) : None;

    /// <summary>A contract count; "Hidden" when amounts are hidden and the server sent none.</summary>
    public static string Contracts(decimal? quantity, bool amountsHidden) =>
        quantity is { } q ? q.ToString("#,0", Invariant) : amountsHidden ? Hidden : None;

    public static string CallOrPut(OptionType type) => type == OptionType.Call ? "Call" : "Put";

    /// <summary>
    /// What a fill does: an option side reads Buy to open, Sell to close and so on; a stock keeps Entry or Exit with the side.
    /// </summary>
    public static string Side(bool isOption, TradeDirection direction, FillSide side) => (isOption, direction, side) switch
    {
        (true, TradeDirection.Long, FillSide.Buy) => "Buy to open",
        (true, TradeDirection.Long, FillSide.Sell) => "Sell to close",
        (true, TradeDirection.Short, FillSide.Sell) => "Sell to open",
        (true, _, _) => "Buy to close",
        (false, TradeDirection.Long, FillSide.Buy) => "Buy (entry)",
        (false, TradeDirection.Long, FillSide.Sell) => "Sell (exit)",
        (false, TradeDirection.Short, FillSide.Sell) => "Sell short (entry)",
        _ => "Buy to cover (exit)",
    };

    public static string Reason(FillReason reason) => reason switch
    {
        FillReason.Expired => "Expired",
        FillReason.Exercised => "Exercised",
        FillReason.Assigned => "Assigned",
        _ => "Trade",
    };

    /// <summary>The reasons an option exit can give: Trade, plus Exercised for a long or Assigned for a short. Expired comes only from Close as expired.</summary>
    public static IReadOnlyList<FillReason> ExitReasons(TradeDirection direction) =>
        direction == TradeDirection.Long ? [FillReason.Trade, FillReason.Exercised] : [FillReason.Trade, FillReason.Assigned];

    public static string Direction(TradeDirection direction) => direction == TradeDirection.Long ? "Long" : "Short";

    public static Color StatusColor(TradeStatus status) => status switch
    {
        TradeStatus.Open => Color.Info,
        TradeStatus.Closed => Color.Default,
        _ => Color.Secondary,
    };

    public static Color PnlColor(decimal? value) => value switch
    {
        > 0m => Color.Success,
        < 0m => Color.Error,
        _ => Color.Default,
    };

    /// <summary>Text for a number field, or empty.</summary>
    public static string Input(decimal? value) => value?.ToString(Invariant) ?? string.Empty;
}
