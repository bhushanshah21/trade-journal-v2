using TradeJournal.Application.Journal;
using TradeJournal.Domain.Trades;

namespace TradeJournal.Application.Trades;

/// <summary>
/// The calculated figures sent to the UI. When the owner hides dollar amounts, every money field (open quantity, entry
/// cost, P&amp;L $, fees, risk $) is null; prices, %, R, size %, notional % and holding time are always sent when they can
/// be computed. Dollar figures are already scaled by an option's multiplier.
/// </summary>
public sealed record TradeMetricsDto(
    decimal? OpenQuantity,
    decimal? AverageEntry,
    decimal? AverageExit,
    decimal? TotalEntryCost,
    decimal? GrossPnl,
    decimal? TotalFees,
    decimal? NetPnl,
    decimal? PnlPercent,
    decimal? AccountPercent,
    decimal? InitialStop,
    decimal? ActiveStop,
    decimal? InitialRisk,
    decimal? RMultiple,
    decimal? RiskPercent,
    decimal? PositionSizePercent,
    TimeSpan? HoldingTime,
    bool HasFills,
    bool HasStop,
    decimal? NotionalPercent = null);

/// <summary>
/// A fill. <see cref="Quantity"/> (shares or contracts) and <see cref="Fees"/> are null while the owner hides dollar
/// amounts. <see cref="Reason"/> is Trade, or for an option exit Expired, Exercised or Assigned.
/// </summary>
public sealed record FillDto(
    Guid Id,
    FillSide Side,
    bool IsEntry,
    decimal? Quantity,
    decimal Price,
    decimal? Fees,
    DateTimeOffset ExecutedAtUtc,
    FillReason Reason = FillReason.Trade);

/// <summary>A row of the stop history, oldest first.</summary>
public sealed record StopDto(Guid Id, decimal Price, DateTimeOffset SetAtUtc, bool IsInitial, bool IsActive);

/// <summary>A target with its planned R (null without a stop).</summary>
public sealed record TargetDto(int Number, decimal Price, decimal Percent, decimal? PlannedR);

/// <summary>
/// A trade list row. Built only by <see cref="TradeMapper"/>. For an option, <see cref="ContractLabel"/> is the contract as
/// one label (for example <c>AAPL 15 Jan 2027 200 C</c>) and the contract fields are set; for a stock they are null and the
/// multiplier is 1. None of them are money fields.
/// </summary>
public sealed record TradeSummaryDto(
    Guid Id,
    Guid PortfolioId,
    string PortfolioName,
    string CurrencyCode,
    string Symbol,
    TradeDirection Direction,
    TradeStyle Style,
    TradeStatus Status,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? OpenedAtUtc,
    DateTimeOffset? ClosedAtUtc,
    TradeMetricsDto Metrics,
    bool IsDeleted,
    bool AmountsHidden,
    uint Version,
    InstrumentType Instrument = InstrumentType.Stock,
    string? ContractLabel = null,
    OptionType? OptionType = null,
    decimal? StrikePrice = null,
    DateOnly? ExpirationDate = null,
    int Multiplier = 1,
    int? DaysToExpiration = null,
    bool PastExpiration = false)
{
    /// <summary>The contract label for an option, the symbol for a stock.</summary>
    public string DisplayName => ContractLabel ?? Symbol;

    /// <summary>The trade's tags, then its mistakes, each by name.</summary>
    public IReadOnlyList<LabelDto> Labels { get; init; } = [];

    /// <summary>The trade's screenshots in order. The images load from each one's URL.</summary>
    public IReadOnlyList<ScreenshotDto> Screenshots { get; init; } = [];

    /// <summary>
    /// True while the owner hides dollar amounts: a screenshot may show amounts the app can't redact, so the page shows a
    /// placeholder and loads an image only when the user asks for it.
    /// </summary>
    public bool ScreenshotsDeferred { get; init; }
}

/// <summary>A trade with its fills, stop history, targets and figures. Built only by <see cref="TradeMapper"/>.</summary>
/// <param name="TargetRows">How many target rows the form shows: max(the admin setting, the rows the trade already has).</param>
public sealed record TradeDetailDto(
    Guid Id,
    Guid PortfolioId,
    string PortfolioName,
    string CurrencyCode,
    InstrumentType Instrument,
    string Symbol,
    TradeDirection Direction,
    TradeStyle Style,
    bool StyleSetByUser,
    TradeStatus Status,
    decimal? PlannedEntryPrice,
    string? Setup,
    string? Notes,
    int? Rating,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    DateTimeOffset? OpenedAtUtc,
    DateTimeOffset? ClosedAtUtc,
    IReadOnlyList<FillDto> Fills,
    IReadOnlyList<StopDto> Stops,
    IReadOnlyList<TargetDto> Targets,
    int TargetRows,
    TradeMetricsDto Metrics,
    bool IsDeleted,
    bool AmountsHidden,
    uint Version,
    string? ContractLabel = null,
    OptionType? OptionType = null,
    decimal? StrikePrice = null,
    DateOnly? ExpirationDate = null,
    int Multiplier = 1,
    int? DaysToExpiration = null,
    bool PastExpiration = false,
    bool CanCloseAsExpired = false)
{
    /// <summary>The contract label for an option, the symbol for a stock.</summary>
    public string DisplayName => ContractLabel ?? Symbol;

    public bool IsOption => Instrument == InstrumentType.Option;

    /// <summary>Days from the first entry to the expiration (the option's time when it was bought or sold); null for a stock.</summary>
    public int? DaysToExpirationAtEntry { get; init; }

    /// <summary>The trade's tags, then its mistakes, each by name.</summary>
    public IReadOnlyList<LabelDto> Labels { get; init; } = [];

    /// <summary>The trade's screenshots in order. The images load from each one's URL.</summary>
    public IReadOnlyList<ScreenshotDto> Screenshots { get; init; } = [];

    /// <summary>
    /// True while the owner hides dollar amounts: a screenshot may show amounts the app can't redact, so the page shows a
    /// placeholder and loads an image only when the user asks for it.
    /// </summary>
    public bool ScreenshotsDeferred { get; init; }
}

/// <summary>A portfolio the user can put a trade in.</summary>
public sealed record TradePortfolioOption(Guid Id, string Name, string CurrencyCode);

/// <summary>What the new trade form needs: the user's active portfolios, the current target count and the default option multiplier.</summary>
public sealed record TradeFormOptions(
    IReadOnlyList<TradePortfolioOption> Portfolios,
    int TargetCount,
    bool AmountsHidden,
    int DefaultMultiplier = ContractMultiplier.Default)
{
    /// <summary>The portfolio of the most recent trade, if it is still one of <see cref="Portfolios"/>; the form picks it.</summary>
    public Guid? LastUsedPortfolioId { get; init; }
}

/// <summary>The new trade form's live preview: only %, R, size % and notional %, never dollar amounts.</summary>
public sealed record TradePreviewDto(decimal? RiskPercent, decimal? PositionSizePercent, IReadOnlyList<TargetDto> Targets, decimal? NotionalPercent = null);
