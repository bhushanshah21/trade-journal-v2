namespace TradeJournal.Application.Portfolios;

/// <summary>User-facing messages shared by the handlers and the repository.</summary>
public static class PortfolioMessages
{
    public const string NotFound = "This portfolio no longer exists.";

    public const string ChangedElsewhere = "This portfolio was changed somewhere else. Reload and try again.";

    public static string DuplicateName(string name) => $"You already have a portfolio named {name}.";

    public static string RestoreNameClash(string name) =>
        $"You already have a portfolio named {name}. Rename one of them before restoring this one.";
}
