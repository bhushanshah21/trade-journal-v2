using TradeJournal.Domain.Trades;

namespace TradeJournal.Application.Trades;

/// <summary>
/// The calculated figures sent to the UI. When the owner hides dollar amounts, every money field (open quantity, entry
/// cost, P&amp;L $, fees, risk $) is null; prices, %, R, size % and holding time are always sent when they can be computed.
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
    bool HasStop);

/// <summary>A fill. <see cref="Quantity"/> and <see cref="Fees"/> are null while the owner hides dollar amounts.</summary>
public sealed record FillDto(Guid Id, FillSide Side, bool IsEntry, decimal? Quantity, decimal Price, decimal? Fees, DateTimeOffset ExecutedAtUtc);

/// <summary>A row of the stop history, oldest first.</summary>
public sealed record StopDto(Guid Id, decimal Price, DateTimeOffset SetAtUtc, bool IsInitial, bool IsActive);

/// <summary>A target with its planned R (null without a stop).</summary>
public sealed record TargetDto(int Number, decimal Price, decimal Percent, decimal? PlannedR);

/// <summary>A trade list row. Built only by <see cref="TradeMapper"/>.</summary>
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
    uint Version);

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
    uint Version);

/// <summary>A portfolio the user can put a trade in.</summary>
public sealed record TradePortfolioOption(Guid Id, string Name, string CurrencyCode);

/// <summary>What the new trade form needs: the user's active portfolios and the current target count.</summary>
public sealed record TradeFormOptions(IReadOnlyList<TradePortfolioOption> Portfolios, int TargetCount, bool AmountsHidden);

/// <summary>The new trade form's live preview: only %, R and size %, never dollar amounts.</summary>
public sealed record TradePreviewDto(decimal? RiskPercent, decimal? PositionSizePercent, IReadOnlyList<TargetDto> Targets);
