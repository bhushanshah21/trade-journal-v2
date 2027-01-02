using TradeJournal.Application.Abstractions;
using TradeJournal.Application.Journal;
using TradeJournal.Application.Portfolios;
using TradeJournal.Application.Preferences;
using TradeJournal.Application.Settings;
using TradeJournal.Domain.Journal;
using TradeJournal.Domain.Portfolios;
using TradeJournal.Domain.Settings;
using TradeJournal.Domain.Trades;

namespace TradeJournal.Application.Trades;

/// <summary>
/// The one place trade DTOs are built. Reads the signed-in user's hide-$ preference once per call, runs
/// <see cref="TradeCalculator"/> with the portfolio's starting balance, and nulls every money field when hiding is on.
/// The starting balance itself is never sent.
/// </summary>
public sealed class TradeMapper(
    ICurrentUser currentUser,
    IUserPreferencesRepository preferences,
    IPortfolioRepository portfolios,
    IAppSettingsRepository settings,
    ITradeLabelRepository labels,
    IDateTimeProvider clock)
{
    public const int NotesExcerptLines = 3;

    public const int NotesExcerptLength = 280;

    public async Task<IReadOnlyList<TradeSummaryDto>> ToSummariesAsync(IReadOnlyList<Trade> trades, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(trades);
        var hide = await AmountsHiddenAsync(cancellationToken).ConfigureAwait(false);
        var owned = await PortfoliosAsync(cancellationToken).ConfigureAwait(false);
        var labelsById = await LabelsAsync(trades, cancellationToken).ConfigureAwait(false);
        var now = clock.UtcNow;
        return trades.Select(t =>
        {
            var portfolio = owned.GetValueOrDefault(t.PortfolioId);
            var metrics = TradeCalculator.Calculate(t, portfolio?.StartingBalance, now);
            var option = OptionFields.From(t, metrics, now);
            return new TradeSummaryDto(
                t.Id,
                t.PortfolioId,
                portfolio?.Name ?? string.Empty,
                portfolio?.CurrencyCode ?? Currency.Default.Code,
                t.Symbol,
                t.Direction,
                t.EffectiveStyle(now),
                t.Status,
                t.CreatedAtUtc,
                t.OpenedAtUtc,
                t.ClosedAtUtc,
                Map(metrics, hide),
                t.IsDeleted,
                hide,
                t.Version,
                t.Instrument,
                option.ContractLabel,
                t.OptionType,
                t.StrikePrice,
                t.ExpirationDate,
                t.Multiplier,
                option.DaysToExpiration,
                option.PastExpiration)
            {
                Labels = LabelsOf(t, labelsById),
                Screenshots = t.Screenshots.Select(ScreenshotDto.From).ToList(),
                ScreenshotsDeferred = hide,
            };
        }).ToList();
    }

    public async Task<TradeDetailDto> ToDetailAsync(Trade trade, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(trade);
        var hide = await AmountsHiddenAsync(cancellationToken).ConfigureAwait(false);
        var owned = await PortfoliosAsync(cancellationToken).ConfigureAwait(false);
        var labelsById = await LabelsAsync([trade], cancellationToken).ConfigureAwait(false);
        var setting = await TargetCountAsync(settings, cancellationToken).ConfigureAwait(false);
        var portfolio = owned.GetValueOrDefault(trade.PortfolioId);
        var now = clock.UtcNow;
        var metrics = TradeCalculator.Calculate(trade, portfolio?.StartingBalance, now);
        var option = OptionFields.From(trade, metrics, now);
        var activeStopId = trade.ActiveStop?.Id;
        var entrySide = trade.EntrySide;

        return new TradeDetailDto(
            trade.Id,
            trade.PortfolioId,
            portfolio?.Name ?? string.Empty,
            portfolio?.CurrencyCode ?? Currency.Default.Code,
            trade.Instrument,
            trade.Symbol,
            trade.Direction,
            trade.EffectiveStyle(now),
            trade.StyleSetByUser,
            trade.Status,
            trade.PlannedEntryPrice,
            trade.Setup,
            trade.Notes,
            trade.Rating,
            trade.CreatedAtUtc,
            trade.UpdatedAtUtc,
            trade.OpenedAtUtc,
            trade.ClosedAtUtc,
            trade.Fills.Select(f => new FillDto(
                f.Id,
                f.Side,
                f.Side == entrySide,
                hide ? null : f.Quantity,
                f.Price,
                hide ? null : f.Fees,
                f.ExecutedAtUtc,
                f.Reason)).ToList(),
            trade.Stops.Select(s => new StopDto(s.Id, s.Price, s.SetAtUtc, s.IsInitial, s.Id == activeStopId)).ToList(),
            metrics.Targets.Select(x => new TargetDto(x.Number, x.Price, x.Percent, x.PlannedR)).ToList(),
            trade.AllowedTargetRows(setting),
            Map(metrics, hide),
            trade.IsDeleted,
            hide,
            trade.Version,
            option.ContractLabel,
            trade.OptionType,
            trade.StrikePrice,
            trade.ExpirationDate,
            trade.Multiplier,
            option.DaysToExpiration,
            option.PastExpiration,
            option.CanCloseAsExpired)
        {
            Labels = LabelsOf(trade, labelsById),
            Screenshots = trade.Screenshots.Select(ScreenshotDto.From).ToList(),
            ScreenshotsDeferred = hide,
            DaysToExpirationAtEntry = metrics.DaysToExpirationAtEntry,
        };
    }

    public async Task<IReadOnlyList<JournalCardDto>> ToCardsAsync(IReadOnlyList<Trade> trades, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(trades);
        var hide = await AmountsHiddenAsync(cancellationToken).ConfigureAwait(false);
        var owned = await PortfoliosAsync(cancellationToken).ConfigureAwait(false);
        var labelsById = await LabelsAsync(trades, cancellationToken).ConfigureAwait(false);
        var now = clock.UtcNow;
        return trades.Select(t =>
        {
            var portfolio = owned.GetValueOrDefault(t.PortfolioId);
            var metrics = TradeCalculator.Calculate(t, portfolio?.StartingBalance, now);
            var screenshots = t.Screenshots;
            return new JournalCardDto(
                t.Id,
                t.PortfolioId,
                portfolio?.Name ?? string.Empty,
                portfolio?.CurrencyCode ?? Currency.Default.Code,
                t.Instrument,
                t.DisplayName,
                t.Direction,
                t.EffectiveStyle(now),
                t.Status,
                t.Setup,
                LabelsOf(t, labelsById),
                t.Rating,
                metrics.RMultiple,
                metrics.PnlPercent,
                hide || !metrics.HasFills ? null : metrics.NetPnl,
                NotesExcerpt(t.Notes),
                screenshots.Count == 0 ? null : ScreenshotDto.From(screenshots[0]),
                screenshots.Count,
                hide,
                hide,
                t.CreatedAtUtc,
                t.OpenedAtUtc,
                t.ClosedAtUtc,
                t.IsDeleted);
        }).ToList();
    }

    /// <summary>The first lines of the notes for a card: at most <see cref="NotesExcerptLines"/> lines and <see cref="NotesExcerptLength"/> characters.</summary>
    public static string? NotesExcerpt(string? notes)
    {
        if (string.IsNullOrWhiteSpace(notes))
        {
            return null;
        }

        var lines = notes.Trim().ReplaceLineEndings("\n").Split('\n');
        var excerpt = string.Join('\n', lines.Take(NotesExcerptLines)).TrimEnd();
        var cut = excerpt.Length > NotesExcerptLength || lines.Length > NotesExcerptLines;
        if (excerpt.Length > NotesExcerptLength)
        {
            excerpt = excerpt[..NotesExcerptLength].TrimEnd();
        }

        return cut ? excerpt + "\u2026" : excerpt;
    }

    /// <summary>The signed-in user's hide-$ setting. Fails closed: with no known user, amounts are hidden.</summary>
    public async Task<bool> AmountsHiddenAsync(CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId)
        {
            return true;
        }

        return await preferences.GetHideDollarAmountsAsync(userId, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The admin setting for the number of target rows (1 to 10, default 3).</summary>
    public static async Task<int> TargetCountAsync(IAppSettingsRepository settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var stored = await settings.GetValueAsync(AppSettingKeys.TradeTargetCount, cancellationToken).ConfigureAwait(false);
        return TradeTargetCount.FromStoredValue(stored).Value;
    }

    internal static TradeMetricsDto Map(TradeMetrics m, bool hide) => new(
        OpenQuantity: hide || !m.HasFills ? null : m.OpenQuantity,
        AverageEntry: m.AverageEntry,
        AverageExit: m.AverageExit,
        TotalEntryCost: hide || !m.HasFills ? null : m.TotalEntryCost,
        GrossPnl: hide || !m.HasFills ? null : m.GrossPnl,
        TotalFees: hide || !m.HasFills ? null : m.TotalFees,
        NetPnl: hide || !m.HasFills ? null : m.NetPnl,
        PnlPercent: m.PnlPercent,
        AccountPercent: m.AccountPercent,
        InitialStop: m.InitialStop,
        ActiveStop: m.ActiveStop,
        InitialRisk: hide ? null : m.InitialRisk,
        RMultiple: m.RMultiple,
        RiskPercent: m.RiskPercent,
        PositionSizePercent: m.PositionSizePercent,
        HoldingTime: m.HoldingTime,
        HasFills: m.HasFills,
        HasStop: m.HasStop,
        NotionalPercent: m.NotionalPercent);

    /// <summary>The option-only fields of a trade's DTOs; all empty for a stock.</summary>
    private readonly record struct OptionFields(string? ContractLabel, int? DaysToExpiration, bool PastExpiration, bool CanCloseAsExpired)
    {
        public static OptionFields From(Trade trade, TradeMetrics metrics, DateTimeOffset nowUtc) =>
            trade.IsOption
                ? new OptionFields(
                    trade.DisplayName,
                    metrics.DaysToExpiration,
                    trade.IsPastExpiration(nowUtc),
                    trade.Status == TradeStatus.Open && trade.ExpirationDate is { } expiration && TradeStyleRule.MarketDate(nowUtc) >= expiration)
                : default;
    }

    /// <summary>The trade's labels, tags first then mistakes, each by name.</summary>
    private static List<LabelDto> LabelsOf(Trade trade, Dictionary<Guid, TradeLabel> labelsById) =>
        trade.LabelIds
            .Select(labelsById.GetValueOrDefault)
            .OfType<TradeLabel>()
            .OrderBy(l => l.Kind)
            .ThenBy(l => l.Name, StringComparer.OrdinalIgnoreCase)
            .Select(l => new LabelDto(l.Id, l.Kind, l.Name))
            .ToList();

    /// <summary>The signed-in user's labels used by these trades, read once.</summary>
    private async Task<Dictionary<Guid, TradeLabel>> LabelsAsync(IReadOnlyList<Trade> trades, CancellationToken cancellationToken)
    {
        var ids = trades.SelectMany(t => t.LabelIds).Distinct().ToList();
        if (ids.Count == 0 || currentUser.UserId is not { } userId)
        {
            return [];
        }

        var found = await labels.GetForOwnerAsync(ids, userId, cancellationToken).ConfigureAwait(false);
        return found.ToDictionary(l => l.Id);
    }

    private async Task<Dictionary<Guid, Portfolio>> PortfoliosAsync(CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId)
        {
            return [];
        }

        var items = await portfolios.ListForOwnerAsync(userId, includeDeleted: true, cancellationToken).ConfigureAwait(false);
        return items.ToDictionary(p => p.Id);
    }
}
