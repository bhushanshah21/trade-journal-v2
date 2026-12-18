using TradeJournal.Domain.Journal;
using TradeJournal.Domain.Trades;

namespace TradeJournal.Application.Journal;

/// <summary>User-facing messages for tags, mistakes and screenshots.</summary>
public static class JournalMessages
{
    public const string LabelNotFound = "This tag or mistake no longer exists.";

    public const string LabelAddedElsewhere = "That tag or mistake was just added somewhere else. Reload and try again.";

    public const string TooManyLabels = Trade.TooManyLabelsMessage;

    public const string ScreenshotNotFound = TradeScreenshot.NotFoundMessage;

    public const string WrongFormat = TradeScreenshot.WrongFormatMessage;

    public const string TooBig = TradeScreenshot.TooBigMessage;

    public const string TooManyScreenshots = TradeScreenshot.TooManyMessage;

    /// <summary>"tag" or "mistake".</summary>
    public static string KindName(LabelKind kind) => kind == LabelKind.Mistake ? "mistake" : "tag";

    /// <summary>For example "You already have a tag called Breakout."</summary>
    public static string NameTaken(LabelKind kind, string name) => $"You already have a {KindName(kind)} called {name}.";
}
