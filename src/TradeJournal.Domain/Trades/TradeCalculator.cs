namespace TradeJournal.Domain.Trades;

/// <summary>A target's planned R: (target - entry) / (entry - stop); null without a stop or an entry.</summary>
public sealed record TargetMetrics(int Number, decimal Price, decimal Percent, decimal? PlannedR);

/// <summary>
/// Everything worked out from a trade's fills, stop and targets. Null means "can't be computed" (no fills, no exits,
/// no stop, or no usable starting balance). Values are not rounded; the UI rounds for display.
/// Open trades show realised figures only: there are no live prices. Dollar figures (entry cost, P&amp;L $, initial risk)
/// are scaled by the contract multiplier; prices, averages, %, R and quantities are not.
/// <see cref="NotionalPercent"/>, <see cref="DaysToExpiration"/> and <see cref="DaysToExpirationAtEntry"/> are for options
/// only and null for stocks.
/// </summary>
public sealed record TradeMetrics(
    decimal OpenQuantity,
    decimal? AverageEntry,
    decimal? AverageExit,
    decimal TotalEntryQuantity,
    decimal TotalEntryCost,
    decimal GrossPnl,
    decimal TotalFees,
    decimal NetPnl,
    decimal? PnlPercent,
    decimal? AccountPercent,
    decimal? InitialStop,
    decimal? ActiveStop,
    decimal? InitialRisk,
    decimal? RMultiple,
    decimal? RiskPercent,
    decimal? PositionSizePercent,
    TimeSpan? HoldingTime,
    IReadOnlyList<TargetMetrics> Targets,
    decimal? NotionalPercent = null,
    int? DaysToExpiration = null,
    int? DaysToExpirationAtEntry = null)
{
    public bool HasFills => TotalEntryQuantity > 0m;

    public bool HasStop => InitialStop is not null;
}

/// <summary>What the new trade form previews as the user types: only %, R, size % and (for options) notional %.</summary>
public sealed record TradePreview(decimal? RiskPercent, decimal? PositionSizePercent, IReadOnlyList<TargetMetrics> Targets, decimal? NotionalPercent = null);

/// <summary>
/// Pure calculations for a trade, with no I/O. Average cost method: average entry is the quantity-weighted average of the
/// entry fill prices; each exit realises (exit - running average entry) x quantity, signed for direction; fees are not
/// folded into prices; net P&amp;L = gross - all fees. Risk uses the initial stop; risk % and size % use the portfolio's
/// starting balance. Prices are per share (the premium for an option), so every dollar figure is multiplied by the
/// trade's multiplier (1 for stocks, usually 100 for options).
/// </summary>
public static class TradeCalculator
{
    public static TradeMetrics Calculate(Trade trade, decimal? startingBalance, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(trade);
        var initialStop = trade.InitialStop?.Price;
        var metrics = Calculate(trade.Direction, trade.States(), initialStop, startingBalance, nowUtc, trade.Multiplier);
        var entryForTargets = trade.PlannedEntryPrice ?? metrics.AverageEntry;
        var targets = trade.Targets
            .Select(t => new TargetMetrics(t.Number, t.Price, t.Percent, PlannedR(t.Price, entryForTargets, initialStop)))
            .ToList();
        return metrics with
        {
            ActiveStop = trade.ActiveStop?.Price,
            Targets = targets,
            NotionalPercent = trade.StrikePrice is { } strike ? NotionalPercent(strike, trade.Multiplier, metrics.TotalEntryQuantity, startingBalance) : null,
            DaysToExpiration = trade.ExpirationDate is { } expiration ? DaysToExpiration(expiration, trade.ClosedAtUtc, nowUtc) : null,
            DaysToExpirationAtEntry = trade.ExpirationDate is { } expiry ? DaysToExpirationAtEntry(expiry, trade.OpenedAtUtc, nowUtc) : null,
        };
    }

    /// <summary>
    /// How much stock an option position controls, as a % of the starting balance: strike x multiplier x total entry
    /// contracts / balance x 100. Null without entries or a usable balance.
    /// </summary>
    public static decimal? NotionalPercent(decimal strike, int multiplier, decimal entryContracts, decimal? startingBalance) =>
        entryContracts > 0m && startingBalance is { } balance && balance > 0m
            ? strike * multiplier * entryContracts / balance * 100m
            : null;

    /// <summary>
    /// Days left: calendar days from today's New York date to the expiration date while the trade is planned or open, or
    /// from the New York date it closed for a closed trade ("DTE at close"). Negative once past the expiration. This is
    /// the one place that decides what DTE means; the UI and the dashboard read it from here.
    /// </summary>
    public static int DaysToExpiration(DateOnly expiration, DateTimeOffset? closedAtUtc, DateTimeOffset nowUtc) =>
        expiration.DayNumber - TradeStyleRule.MarketDate(closedAtUtc ?? nowUtc).DayNumber;

    /// <summary>
    /// Calendar days from the New York date of the first entry (or today's New York date while planned) to the expiration
    /// date: the time the option had when it was bought or sold.
    /// </summary>
    public static int DaysToExpirationAtEntry(DateOnly expiration, DateTimeOffset? openedAtUtc, DateTimeOffset nowUtc) =>
        expiration.DayNumber - TradeStyleRule.MarketDate(openedAtUtc ?? nowUtc).DayNumber;

    /// <summary>
    /// The figures for a sequence of fills (already valid); targets, the active stop and the option-only figures are left
    /// empty. Dollar figures are multiplied by <paramref name="multiplier"/>.
    /// </summary>
    public static TradeMetrics Calculate(
        TradeDirection direction,
        IEnumerable<FillState> fills,
        decimal? initialStop,
        decimal? startingBalance,
        DateTimeOffset nowUtc,
        int multiplier = ContractMultiplier.Stock)
    {
        var ordered = TradeReplay.Order(fills);
        var entrySide = TradeReplay.EntrySide(direction);
        var sign = direction == TradeDirection.Long ? 1m : -1m;

        decimal position = 0m, runningCost = 0m;
        decimal entryQuantity = 0m, entryCost = 0m, exitQuantity = 0m, exitValue = 0m, gross = 0m, fees = 0m;
        DateTimeOffset? firstEntry = null, lastExit = null;

        foreach (var fill in ordered)
        {
            fees += fill.Fees;
            if (fill.Side == entrySide)
            {
                firstEntry ??= fill.ExecutedAtUtc;
                position += fill.Quantity;
                runningCost += fill.Quantity * fill.Price;
                entryQuantity += fill.Quantity;
                entryCost += fill.Quantity * fill.Price;
            }
            else
            {
                var averageCost = position == 0m ? 0m : runningCost / position;
                gross += sign * (fill.Price - averageCost) * fill.Quantity;
                runningCost -= averageCost * fill.Quantity;
                position -= fill.Quantity;
                if (position == 0m)
                {
                    runningCost = 0m;
                }

                exitQuantity += fill.Quantity;
                exitValue += fill.Quantity * fill.Price;
                lastExit = fill.ExecutedAtUtc;
            }
        }

        var averageEntry = entryQuantity > 0m ? entryCost / entryQuantity : (decimal?)null;
        var averageExit = exitQuantity > 0m ? exitValue / exitQuantity : (decimal?)null;

        // Prices are per share; dollar figures are per contract of `multiplier` shares. Fees are already dollars.
        decimal scale = multiplier;
        entryCost *= scale;
        gross *= scale;
        var net = gross - fees;
        var balance = startingBalance is > 0m ? startingBalance : null;

        decimal? initialRisk = initialStop is { } stop && averageEntry is { } avg ? Math.Abs(avg - stop) * entryQuantity * scale : null;
        if (initialRisk == 0m)
        {
            initialRisk = null;
        }

        TimeSpan? holding = firstEntry is { } opened
            ? (position == 0m && lastExit is { } closed ? closed : nowUtc) - opened
            : null;

        return new TradeMetrics(
            OpenQuantity: position,
            AverageEntry: averageEntry,
            AverageExit: averageExit,
            TotalEntryQuantity: entryQuantity,
            TotalEntryCost: entryCost,
            GrossPnl: gross,
            TotalFees: fees,
            NetPnl: net,
            PnlPercent: entryCost > 0m ? net / entryCost * 100m : null,
            AccountPercent: balance is { } b1 && entryQuantity > 0m ? net / b1 * 100m : null,
            InitialStop: initialStop,
            ActiveStop: initialStop,
            InitialRisk: initialRisk,
            RMultiple: initialRisk is { } risk && entryQuantity > 0m ? net / risk : null,
            RiskPercent: initialRisk is { } r && balance is { } b2 ? r / b2 * 100m : null,
            PositionSizePercent: entryCost > 0m && balance is { } b3 ? entryCost / b3 * 100m : null,
            HoldingTime: holding,
            Targets: []);
    }

    /// <summary>
    /// The new trade form's preview: planned R per target, and risk % and size % when a first fill is given (scaled by the
    /// multiplier), plus notional % for an option with a strike. Uses the planned entry for R when set, otherwise the
    /// first fill's price.
    /// </summary>
    public static TradePreview Preview(
        decimal? plannedEntry,
        decimal? initialStop,
        IEnumerable<(int Number, decimal Price, decimal Percent)> targets,
        decimal? firstFillQuantity,
        decimal? firstFillPrice,
        decimal? startingBalance,
        int multiplier = ContractMultiplier.Stock,
        decimal? strike = null)
    {
        ArgumentNullException.ThrowIfNull(targets);
        var balance = startingBalance is > 0m ? startingBalance : null;
        var entry = plannedEntry ?? firstFillPrice;
        var riskBasis = firstFillPrice ?? plannedEntry;

        decimal? sizePercent = firstFillQuantity is { } q && firstFillPrice is { } p && balance is { } b
            ? q * p * multiplier / b * 100m
            : null;
        decimal? riskPercent = firstFillQuantity is { } q2 && riskBasis is { } e && initialStop is { } s && balance is { } b2 && e != s
            ? Math.Abs(e - s) * q2 * multiplier / b2 * 100m
            : null;
        var notionalPercent = strike is { } k && firstFillQuantity is { } q3 ? NotionalPercent(k, multiplier, q3, balance) : null;

        var rows = targets.Select(t => new TargetMetrics(t.Number, t.Price, t.Percent, PlannedR(t.Price, entry, initialStop))).ToList();
        return new TradePreview(riskPercent, sizePercent, rows, notionalPercent);
    }

    /// <summary>(target - entry) / (entry - stop): positive when the target is on the winning side for either direction.</summary>
    public static decimal? PlannedR(decimal target, decimal? entry, decimal? stop) =>
        entry is { } e && stop is { } s && e != s ? (target - e) / (e - s) : null;
}
