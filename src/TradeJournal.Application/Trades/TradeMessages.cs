using TradeJournal.Domain.Trades;

namespace TradeJournal.Application.Trades;

/// <summary>User-facing messages shared by the trade handlers, the repository and the pages.</summary>
public static class TradeMessages
{
    public const string NotFound = "This trade no longer exists.";

    public const string FillNotFound = "This fill no longer exists.";

    public const string ChangedElsewhere = "This trade was changed somewhere else. Reload and try again.";

    public const string ChoosePortfolio = "Choose one of your portfolios.";

    public const string RestorePortfolioFirst = "This trade's portfolio is deleted. Restore the portfolio first.";

    public const string PortfolioHasTrades = "Delete this portfolio's trades first.";

    public const string CurrencyLocked = "You can't change the currency of a portfolio that has trades.";

    public const string NotDeleted = "This trade isn't deleted.";

    public const string ContractLocked = Trade.ContractLockedMessage;

    public const string NotExpiredYet = Trade.NotExpiredYetMessage;

    public const string ExerciseLongOnly = Trade.ExerciseLongOnlyMessage;

    public const string AssignmentShortOnly = Trade.AssignmentShortOnlyMessage;

    public const string UseCloseAsExpired = Trade.UseCloseAsExpiredMessage;
}
