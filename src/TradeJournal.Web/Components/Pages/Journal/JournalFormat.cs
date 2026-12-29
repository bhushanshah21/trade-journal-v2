using System.Globalization;
using MudBlazor;
using TradeJournal.Domain.Journal;
using TradeJournal.Web.Components.Pages.Trades;

namespace TradeJournal.Web.Components.Pages.Journal;

/// <summary>How journal and stats figures are shown. Money the server withheld shows as "Hidden".</summary>
public static class JournalFormat
{
    public const string NoLosses = "No losses";

    public const string ScreenshotPlaceholder = "May show dollar amounts";

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    /// <summary>Tags in the primary colour, mistakes in the warning colour.</summary>
    public static Color LabelColor(LabelKind kind) => kind == LabelKind.Mistake ? Color.Warning : Color.Primary;

    /// <summary>An R figure such as "1.25R", or a dash when there's none.</summary>
    public static string R(decimal? r) => r is { } v ? v.ToString("0.00", Invariant) + "R" : TradeFormat.None;

    /// <summary>A ratio such as profit factor, to two places.</summary>
    public static string Ratio(decimal? value) => value is { } v ? v.ToString("0.00", Invariant) : TradeFormat.None;

    /// <summary>A profit factor; "No losses" when there are trades and none lost.</summary>
    public static string ProfitFactor(decimal? value, int trades, int losses) =>
        value is not null ? Ratio(value) : losses == 0 && trades > 0 ? NoLosses : TradeFormat.None;

    /// <summary>One profit factor for one currency; with several, each with its currency code.</summary>
    public static string ProfitFactor(IReadOnlyList<(string CurrencyCode, decimal? Value, int Trades, int Losses)> currencies)
    {
        ArgumentNullException.ThrowIfNull(currencies);
        return currencies.Count switch
        {
            0 => TradeFormat.None,
            1 => ProfitFactor(currencies[0].Value, currencies[0].Trades, currencies[0].Losses),
            _ => string.Join("; ", currencies.Select(c => $"{c.CurrencyCode} {ProfitFactor(c.Value, c.Trades, c.Losses)}")),
        };
    }

    /// <summary>A money amount with its currency code, for example "USD 1,234.50"; "Hidden" when the server withheld it.</summary>
    public static string Money(decimal? amount, string currencyCode, bool amountsHidden) =>
        amount is null ? TradeFormat.Money(null, currencyCode, amountsHidden) : $"{currencyCode} {TradeFormat.Money(amount, currencyCode, amountsHidden)}";

    /// <summary>Amounts in several currencies, never added together.</summary>
    public static string Money(IReadOnlyList<CurrencyAmount> amounts, bool amountsHidden)
    {
        ArgumentNullException.ThrowIfNull(amounts);
        if (amountsHidden)
        {
            return TradeFormat.Hidden;
        }

        return amounts.Count == 0 ? TradeFormat.None : string.Join("; ", amounts.Select(a => Money(a.Amount, a.CurrencyCode, false)));
    }

    /// <summary>A whole count, for example "1,250".</summary>
    public static string Count(int value) => value.ToString("#,0", Invariant);

    /// <summary>A day heading, for example "Tuesday 8 December 2026".</summary>
    public static string Day(DateOnly day) => day.ToString("dddd d MMMM yyyy", Invariant);

    /// <summary>A short date for chart labels, for example "2026-12-08".</summary>
    public static string ShortDate(DateTimeOffset local) => local.ToString("yyyy-MM-dd", Invariant);
}
