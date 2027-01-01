using System.Globalization;
using TradeJournal.Domain.Auditing;
using TradeJournal.Domain.Common;
using TradeJournal.Domain.Journal;

namespace TradeJournal.Domain.Trades;

/// <summary>
/// A stock or single-leg option trade in one of the owner's portfolios: the plan (planned entry, stop, targets), the fills,
/// and the notes. For an option, prices on fills, stops and targets are the premium per share, and the contract (call or
/// put, strike, expiration, multiplier) is stored on the trade; a stock has a multiplier of 1 and no contract.
/// Status, open and close times and the automatic Day or Swing label are derived from the fills on every change.
/// Fills, stops and targets change only through this class, and every change moves <see cref="UpdatedAtUtc"/> so the
/// trade row's version moves and concurrent edits to any part of a trade conflict.
/// </summary>
public sealed class Trade : IAuditable, IOwnedByUser, ISoftDeletable
{
    /// <summary>How far in the future a fill time may be, to allow for clock differences.</summary>
    public static readonly TimeSpan FutureFillTolerance = TimeSpan.FromMinutes(5);

    public const string ContractLockedMessage = "The contract can't change once the trade has fills.";
    public const string NotAnOptionMessage = "Only an option trade has a contract.";
    public const string NotExpiredYetMessage = "This option hasn't expired yet.";
    public const string ExerciseLongOnlyMessage = "Exercise is for options you bought.";
    public const string AssignmentShortOnlyMessage = "Assignment is for options you sold.";
    public const string StockReasonMessage = "Expired, exercised and assigned are only for options.";
    public const string UseCloseAsExpiredMessage = "Use Close as expired to record an option expiring.";

    /// <summary>The most tags and mistakes, together, that one trade can have.</summary>
    public const int MaxLabels = 20;

    public const string TooManyLabelsMessage = "A trade can have up to 20 tags and mistakes.";
    public const string DuplicateLabelMessage = "Each tag or mistake can only be on a trade once.";
    public const string LabelOwnerMessage = "A trade can only use its owner's tags and mistakes.";

    private readonly List<TradeFill> _fills = [];
    private readonly List<TradeStop> _stops = [];
    private readonly List<TradeTarget> _targets = [];
    private readonly List<TradeLabelLink> _labelLinks = [];
    private readonly List<TradeScreenshot> _screenshots = [];

    private Trade()
    {
    }

    /// <param name="style">The style the user picked, or null to leave it automatic (Day unless held past a New York date).</param>
    /// <param name="instrument">Stock or Option; chosen here and never changed.</param>
    /// <param name="contract">The option contract: required for an option, null for a stock.</param>
    public Trade(
        Guid ownerUserId,
        Guid portfolioId,
        Symbol symbol,
        TradeDirection direction,
        TradeStyle? style,
        Price? plannedEntry,
        string? setup,
        string? notes,
        Rating? rating,
        DateTimeOffset nowUtc,
        InstrumentType instrument = InstrumentType.Stock,
        OptionContract? contract = null)
    {
        ArgumentNullException.ThrowIfNull(symbol);
        if (ownerUserId == Guid.Empty)
        {
            throw new DomainException("A trade needs an owner.");
        }

        if (portfolioId == Guid.Empty)
        {
            throw new DomainException("A trade needs a portfolio.");
        }

        EnsureText(setup, notes);
        EnsureInstrument(instrument, contract);

        Id = Guid.CreateVersion7(nowUtc);
        OwnerUserId = ownerUserId;
        PortfolioId = portfolioId;
        Instrument = instrument;
        Multiplier = ContractMultiplier.Stock;
        if (contract is not null)
        {
            SetContract(contract);
        }

        Symbol = symbol.Value;
        Direction = direction;
        Style = style ?? TradeStyle.Day;
        StyleSetByUser = style is not null;
        Status = TradeStatus.Planned;
        PlannedEntryPrice = plannedEntry?.Value;
        Setup = TradeText.Clean(setup);
        Notes = TradeText.Clean(notes);
        Rating = rating?.Value;
        CreatedAtUtc = nowUtc;
        UpdatedAtUtc = nowUtc;
    }

    public Guid Id { get; private set; }

    public Guid OwnerUserId { get; private set; }

    public Guid PortfolioId { get; private set; }

    public InstrumentType Instrument { get; private set; }

    /// <summary>For an option, the underlying's symbol.</summary>
    public string Symbol { get; private set; } = string.Empty;

    /// <summary>Shares per contract: 1 for a stock, 1 to 10,000 (usually 100) for an option. Dollar figures are scaled by it.</summary>
    public int Multiplier { get; private set; } = ContractMultiplier.Stock;

    /// <summary>Call or put; null for a stock.</summary>
    public OptionType? OptionType { get; private set; }

    /// <summary>The option's strike; null for a stock.</summary>
    public decimal? StrikePrice { get; private set; }

    /// <summary>The option's expiration date in New York; null for a stock.</summary>
    public DateOnly? ExpirationDate { get; private set; }

    public bool IsOption => Instrument == InstrumentType.Option;

    /// <summary>The option contract built from the stored fields, or null for a stock.</summary>
    public OptionContract? Contract =>
        IsOption && OptionType is { } type && StrikePrice is { } strike && ExpirationDate is { } expiration
            ? new OptionContract(type, Strike.Create(strike), OptionExpiration.FromStored(expiration), ContractMultiplier.Create(Multiplier))
            : null;

    /// <summary>The contract label for an option (for example <c>AAPL 15 Jan 2027 200 C</c>), or the symbol for a stock.</summary>
    public string DisplayName =>
        IsOption && OptionType is { } type && StrikePrice is { } strike && ExpirationDate is { } expiration
            ? OptionContract.FormatLabel(Symbol, type, strike, expiration)
            : Symbol;

    public TradeDirection Direction { get; private set; }

    public TradeStyle Style { get; private set; }

    /// <summary>True once the user picked the style; the automatic Swing rule then never changes it.</summary>
    public bool StyleSetByUser { get; private set; }

    /// <summary>The style to show now; see <see cref="TradeStyleRule.Effective"/>.</summary>
    public TradeStyle EffectiveStyle(DateTimeOffset nowUtc) => TradeStyleRule.Effective(Style, StyleSetByUser, OpenedAtUtc, ClosedAtUtc, nowUtc);

    public TradeStatus Status { get; private set; }

    /// <summary>Time of the first entry fill; derived from the fills and stored for lists.</summary>
    public DateTimeOffset? OpenedAtUtc { get; private set; }

    /// <summary>Time of the fill that took the position back to zero; derived from the fills and stored for lists.</summary>
    public DateTimeOffset? ClosedAtUtc { get; private set; }

    public decimal? PlannedEntryPrice { get; private set; }

    public string? Setup { get; private set; }

    public string? Notes { get; private set; }

    public int? Rating { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public bool IsDeleted { get; private set; }

    public DateTimeOffset? DeletedAtUtc { get; private set; }

    public Guid? DeletedByUserId { get; private set; }

    /// <summary>Row version for optimistic concurrency (PostgreSQL xmin). Set by the database; not audited.</summary>
    [AuditIgnore]
    public uint Version { get; private set; }

    /// <summary>Fills in time order, ties broken by creation order.</summary>
    public IReadOnlyList<TradeFill> Fills => _fills.OrderBy(f => f.ExecutedAtUtc).ThenBy(f => f.Sequence).ToList();

    /// <summary>Stop history, oldest first: the initial stop, then each move.</summary>
    public IReadOnlyList<TradeStop> Stops => _stops.OrderBy(s => s.Sequence).ToList();

    /// <summary>Targets by number.</summary>
    public IReadOnlyList<TradeTarget> Targets => _targets.OrderBy(t => t.Number).ToList();

    /// <summary>The trade's tags and mistakes, as links to the owner's labels.</summary>
    public IReadOnlyList<TradeLabelLink> LabelLinks => _labelLinks.ToList();

    /// <summary>The ids of the trade's tags and mistakes.</summary>
    public IReadOnlyList<Guid> LabelIds => _labelLinks.Select(l => l.LabelId).ToList();

    /// <summary>Screenshot metadata in the trade's order (the bytes are stored apart).</summary>
    public IReadOnlyList<TradeScreenshot> Screenshots => _screenshots.OrderBy(s => s.Sequence).ToList();

    public TradeStop? InitialStop => _stops.FirstOrDefault(s => s.IsInitial);

    /// <summary>The latest stop row, or null when no stop is set.</summary>
    public TradeStop? ActiveStop => _stops.OrderBy(s => s.Sequence).LastOrDefault();

    public FillSide EntrySide => TradeReplay.EntrySide(Direction);

    public FillSide ExitSide => TradeReplay.ExitSide(Direction);

    /// <summary>The price stops and targets are checked against: the planned entry, or else the first entry fill's price.</summary>
    public decimal? ReferenceEntryPrice => PlannedEntryPrice ?? Replay(States()).FirstEntryPrice;

    /// <summary>The highest target number stored, so a lowered admin setting never drops rows.</summary>
    public int TargetRowsInUse => _targets.Count == 0 ? 0 : _targets.Max(t => t.Number);

    // ------------------------------------------------------------------ fills

    /// <summary>
    /// Adds a fill after checking that the whole sequence stays valid. An option's quantity is a whole number of contracts,
    /// and its exit can be Exercised (bought options) or Assigned (sold options); an expiry goes through
    /// <see cref="CloseAsExpired"/>. A stock fill is always a Trade.
    /// </summary>
    public TradeFill AddFill(
        FillSide side, Quantity quantity, Price price, decimal fees, DateTimeOffset executedAtUtc, DateTimeOffset nowUtc, FillReason reason = FillReason.Trade)
    {
        ArgumentNullException.ThrowIfNull(quantity);
        ArgumentNullException.ThrowIfNull(price);
        EnsureNotDeleted();
        EnsureQuantity(quantity.Value);
        EnsureReason(side, reason);
        EnsureFees(fees);
        EnsureNotInFuture(executedAtUtc, nowUtc);
        return Append(side, quantity.Value, price.Value, fees, executedAtUtc, nowUtc, reason);
    }

    /// <summary>
    /// Adds an exit for <paramref name="percent"/> of the position open at <paramref name="executedAtUtc"/>. The quantity is
    /// rounded down to 4 decimal places (whole contracts for an option); 100% always closes the position exactly.
    /// </summary>
    public TradeFill AddExitByPercent(
        decimal percent, Price price, decimal fees, DateTimeOffset executedAtUtc, DateTimeOffset nowUtc, FillReason reason = FillReason.Trade)
    {
        ArgumentNullException.ThrowIfNull(price);
        EnsureNotDeleted();
        if (ExitPercent.Check(percent) is { } error)
        {
            throw new DomainException(error);
        }

        var open = TradeReplay.OpenQuantityAt(Direction, States(), executedAtUtc.ToUniversalTime());
        if (open <= 0m)
        {
            throw new DomainException("There's no open position to exit at that time.");
        }

        var quantity = percent == ExitPercent.Max
            ? open
            : decimal.Round(open * percent / 100m, IsOption ? 0 : Trades.Quantity.DecimalPlaces, MidpointRounding.ToZero);
        if (quantity <= 0m)
        {
            throw new DomainException(IsOption
                ? ContractQuantity.LessThanOneMessage
                : "That % of the open position comes to less than the smallest quantity. Use a bigger %.");
        }

        return AddFill(ExitSide, Trades.Quantity.Create(quantity), price, fees, executedAtUtc, nowUtc, reason);
    }

    /// <summary>
    /// Changes a fill after checking that the whole sequence stays valid. A null quantity or fees keeps the stored value
    /// (the dialog sends null while dollar amounts are hidden), and a null reason keeps the stored reason. An expiry fill
    /// can't be edited; delete it instead.
    /// </summary>
    /// <returns>True when anything changed.</returns>
    public bool EditFill(
        Guid fillId,
        FillSide side,
        Quantity? quantity,
        Price price,
        decimal? fees,
        DateTimeOffset executedAtUtc,
        DateTimeOffset nowUtc,
        FillReason? reason = null)
    {
        ArgumentNullException.ThrowIfNull(price);
        EnsureNotDeleted();
        var fill = FindFill(fillId);
        if (fill.Reason == FillReason.Expired)
        {
            throw new DomainException("An expiry fill can't be edited. Delete it to reopen the trade.");
        }

        var newQuantity = quantity?.Value ?? fill.Quantity;
        var newFees = fees ?? fill.Fees;
        var newTime = executedAtUtc.ToUniversalTime();
        var newReason = reason ?? fill.Reason;
        EnsureQuantity(newQuantity);
        EnsureReason(side, newReason);
        EnsureFees(newFees);
        if (newTime != fill.ExecutedAtUtc)
        {
            EnsureNotInFuture(newTime, nowUtc);
        }

        if (fill.Side == side && fill.Quantity == newQuantity && fill.Price == price.Value && fill.Fees == newFees && fill.ExecutedAtUtc == newTime
            && fill.Reason == newReason)
        {
            return false;
        }

        var states = _fills.Select(f => f.Id == fillId
            ? new FillState(side, newQuantity, price.Value, newFees, newTime, f.Sequence, newReason)
            : State(f));
        var result = Replay(states);

        fill.Set(side, newQuantity, price.Value, newFees, newTime, newReason);
        Apply(result, nowUtc);
        return true;
    }

    /// <summary>
    /// Closes an open option that expired worthless: one exit fill for the whole open position at price 0 with 0 fees,
    /// reason Expired, dated 4:00 PM New York on the expiration date, or at the last fill's time if that is later (a fill
    /// can be dated until midnight New York). On a tie the expiry fill orders after the last fill by sequence. Refused
    /// before the expiration date.
    /// </summary>
    public TradeFill CloseAsExpired(DateTimeOffset nowUtc)
    {
        EnsureNotDeleted();
        if (Contract is not { } contract)
        {
            throw new DomainException("Only an option can expire.");
        }

        if (Status != TradeStatus.Open)
        {
            throw new DomainException("Only an open option can be closed as expired.");
        }

        if (TradeStyleRule.MarketDate(nowUtc) < contract.Expiration.Value)
        {
            throw new DomainException(NotExpiredYetMessage);
        }

        var open = Replay(States()).OpenQuantity;
        DateTimeOffset? lastFill = _fills.Count == 0 ? null : _fills.Max(f => f.ExecutedAtUtc);
        var executedAt = contract.Expiration.ExpiryFillTimeUtc(lastFill);
        return Append(ExitSide, open, 0m, 0m, executedAt, nowUtc, FillReason.Expired);
    }

    /// <summary>True for an Open option whose expiration date is before today in New York.</summary>
    public bool IsPastExpiration(DateTimeOffset nowUtc) =>
        IsOption && Status == TradeStatus.Open && ExpirationDate is { } expiration && expiration < TradeStyleRule.MarketDate(nowUtc);

    /// <summary>Deletes a fill after checking that the remaining sequence stays valid. Deleting the last exit reopens the trade.</summary>
    public void RemoveFill(Guid fillId, DateTimeOffset nowUtc)
    {
        EnsureNotDeleted();
        var fill = FindFill(fillId);
        var result = Replay(_fills.Where(f => f.Id != fillId).Select(State));
        _fills.Remove(fill);
        Apply(result, nowUtc);
    }

    public bool HasFill(Guid fillId) => _fills.Any(f => f.Id == fillId);

    // ------------------------------------------------------------------ stops

    /// <summary>
    /// Sets or corrects the initial stop, which must be on the losing side of the entry. Null clears every stop row.
    /// </summary>
    /// <returns>True when anything changed.</returns>
    public bool SetInitialStop(Price? price, DateTimeOffset nowUtc)
    {
        EnsureNotDeleted();
        if (price is null)
        {
            return ClearStop(nowUtc);
        }

        EnsureStopSide(price.Value, ReferenceEntryPrice);
        if (InitialStop is { } initial)
        {
            if (initial.Price == price.Value)
            {
                return false;
            }

            initial.Correct(price.Value);
        }
        else
        {
            _stops.Add(new TradeStop(this, NextStopSequence(), price.Value, isInitial: true, nowUtc));
        }

        Touch(nowUtc);
        return true;
    }

    /// <summary>Moves the stop (for example a trailing stop). Any positive price, so a move can lock in profit.</summary>
    public TradeStop MoveStop(Price price, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(price);
        EnsureNotDeleted();
        if (InitialStop is null)
        {
            throw new DomainException("Set an initial stop before moving it.");
        }

        var stop = new TradeStop(this, NextStopSequence(), price.Value, isInitial: false, nowUtc);
        _stops.Add(stop);
        Touch(nowUtc);
        return stop;
    }

    /// <summary>Removes the latest stop move; the one before it becomes active again. The initial stop can't be undone.</summary>
    public void UndoLastStopMove(DateTimeOffset nowUtc)
    {
        EnsureNotDeleted();
        var last = _stops.Where(s => !s.IsInitial).OrderBy(s => s.Sequence).LastOrDefault()
            ?? throw new DomainException("There's no stop move to undo.");
        _stops.Remove(last);
        Touch(nowUtc);
    }

    /// <summary>Removes every stop row.</summary>
    /// <returns>True when there was a stop to remove.</returns>
    public bool ClearStop(DateTimeOffset nowUtc)
    {
        EnsureNotDeleted();
        if (_stops.Count == 0)
        {
            return false;
        }

        _stops.Clear();
        Touch(nowUtc);
        return true;
    }

    // ------------------------------------------------------------------ targets

    /// <summary>
    /// Replaces the targets. Blank rows are skipped; a filled row needs both a price and a %; prices must be on the
    /// winning side of the entry; the %s add up to at most 100; and there can be at most max(<paramref name="maxRows"/>,
    /// <see cref="TargetRowsInUse"/>) rows, so a lowered setting never drops rows a trade already has.
    /// </summary>
    /// <returns>True when anything changed.</returns>
    public bool SetTargets(IReadOnlyList<TargetInput> rows, int maxRows, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(rows);
        EnsureNotDeleted();
        var filled = CheckTargets(Direction, rows, AllowedTargetRows(maxRows), ReferenceEntryPrice);

        var changed = false;
        foreach (var existing in _targets.Where(t => !filled.ContainsKey(t.Number)).ToList())
        {
            _targets.Remove(existing);
            changed = true;
        }

        foreach (var (number, (price, percent)) in filled.OrderBy(kv => kv.Key))
        {
            if (_targets.FirstOrDefault(t => t.Number == number) is { } target)
            {
                changed |= target.Set(price, percent);
            }
            else
            {
                _targets.Add(new TradeTarget(this, number, price, percent, nowUtc));
                changed = true;
            }
        }

        if (changed)
        {
            Touch(nowUtc);
        }

        return changed;
    }

    /// <summary>The number of target rows the form shows and accepts: max(the admin setting, the rows in use).</summary>
    public int AllowedTargetRows(int setting) => Math.Min(TradeTarget.MaxNumber, Math.Max(setting, TargetRowsInUse));

    // ------------------------------------------------------------------ tags and mistakes

    /// <summary>
    /// Replaces the trade's tags and mistakes with <paramref name="labels"/>: they must belong to the trade's owner, at most
    /// <see cref="MaxLabels"/> in total, each once. Only real changes add or remove links, so only they are audited.
    /// </summary>
    /// <returns>True when anything changed.</returns>
    public bool SetLabels(IReadOnlyCollection<TradeLabel> labels, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(labels);
        EnsureNotDeleted();
        if (labels.Any(l => l is null || l.OwnerUserId != OwnerUserId))
        {
            throw new DomainException(LabelOwnerMessage);
        }

        if (labels.Select(l => l.Id).Distinct().Count() != labels.Count)
        {
            throw new DomainException(DuplicateLabelMessage);
        }

        if (labels.Count > MaxLabels)
        {
            throw new DomainException(TooManyLabelsMessage);
        }

        var wanted = labels.Select(l => l.Id).ToHashSet();
        var removed = _labelLinks.RemoveAll(l => !wanted.Contains(l.LabelId));
        var existing = _labelLinks.Select(l => l.LabelId).ToHashSet();
        var added = 0;
        foreach (var label in labels.Where(l => !existing.Contains(l.Id)))
        {
            _labelLinks.Add(new TradeLabelLink(this, label, nowUtc));
            added++;
        }

        if (removed == 0 && added == 0)
        {
            return false;
        }

        Touch(nowUtc);
        return true;
    }

    // ------------------------------------------------------------------ screenshots

    /// <summary>
    /// Adds a screenshot's metadata at the end of the order: at most <see cref="TradeScreenshot.MaxPerTrade"/> per trade,
    /// 1 byte to 5 MB, with the SHA-256 of its bytes. The caller stores the bytes as a <see cref="TradeScreenshotContent"/>
    /// in the same unit of work.
    /// </summary>
    public TradeScreenshot AddScreenshot(ScreenshotFormat format, long sizeBytes, string sha256, ScreenshotCaption? caption, DateTimeOffset nowUtc)
    {
        EnsureNotDeleted();
        if (!Enum.IsDefined(format))
        {
            throw new DomainException(TradeScreenshot.WrongFormatMessage);
        }

        if (sizeBytes < 1)
        {
            throw new DomainException(TradeScreenshot.EmptyMessage);
        }

        if (sizeBytes > TradeScreenshot.MaxSizeBytes)
        {
            throw new DomainException(TradeScreenshot.TooBigMessage);
        }

        if (!TradeScreenshot.IsSha256Hex(sha256))
        {
            throw new DomainException("A screenshot needs the SHA-256 of its bytes.");
        }

        if (_screenshots.Count >= TradeScreenshot.MaxPerTrade)
        {
            throw new DomainException(TradeScreenshot.TooManyMessage);
        }

        var screenshot = new TradeScreenshot(this, _screenshots.Count, format, (int)sizeBytes, sha256, caption?.Value, nowUtc);
        _screenshots.Add(screenshot);
        Touch(nowUtc);
        return screenshot;
    }

    /// <summary>Sets or clears a screenshot's caption.</summary>
    /// <returns>True when the caption changed.</returns>
    public bool EditScreenshotCaption(Guid screenshotId, ScreenshotCaption? caption, DateTimeOffset nowUtc)
    {
        EnsureNotDeleted();
        if (!FindScreenshot(screenshotId).SetCaption(caption?.Value))
        {
            return false;
        }

        Touch(nowUtc);
        return true;
    }

    /// <summary>Removes a screenshot's metadata (the database deletes its bytes with it); the rest close the gap in the order.</summary>
    public void RemoveScreenshot(Guid screenshotId, DateTimeOffset nowUtc)
    {
        EnsureNotDeleted();
        var screenshot = FindScreenshot(screenshotId);
        var remaining = Screenshots.Where(s => s.Id != screenshotId).ToList();
        _screenshots.Remove(screenshot);
        Renumber(remaining);
        Touch(nowUtc);
    }

    /// <summary>Moves a screenshot to <paramref name="newIndex"/> (from 0) in the trade's order.</summary>
    /// <returns>True when the order changed.</returns>
    public bool MoveScreenshot(Guid screenshotId, int newIndex, DateTimeOffset nowUtc)
    {
        EnsureNotDeleted();
        var screenshot = FindScreenshot(screenshotId);
        if (newIndex < 0 || newIndex >= _screenshots.Count)
        {
            throw new DomainException("That position is outside this trade's screenshots.");
        }

        var ordered = Screenshots.Where(s => s.Id != screenshotId).ToList();
        ordered.Insert(newIndex, screenshot);
        if (!Renumber(ordered))
        {
            return false;
        }

        Touch(nowUtc);
        return true;
    }

    public bool HasScreenshot(Guid screenshotId) => _screenshots.Any(s => s.Id == screenshotId);

    // ------------------------------------------------------------------ contract

    /// <summary>
    /// Changes an option's contract (call or put, strike, expiration, multiplier). Allowed only while the trade has no fills,
    /// like the direction. Stops and targets are on the premium, so they don't need re-checking.
    /// </summary>
    /// <returns>True when anything changed.</returns>
    public bool EditContract(OptionContract contract, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(contract);
        EnsureNotDeleted();
        if (!IsOption)
        {
            throw new DomainException(NotAnOptionMessage);
        }

        if (_fills.Count > 0)
        {
            throw new DomainException(ContractLockedMessage);
        }

        if (contract == Contract)
        {
            return false;
        }

        SetContract(contract);
        Touch(nowUtc);
        return true;
    }

    // ------------------------------------------------------------------ details

    /// <summary>
    /// Edits the plan and journal fields. A null <paramref name="style"/> keeps the current style; a value sets it by hand,
    /// after which the automatic Swing rule leaves it alone. A new planned entry must keep the stop and targets on the
    /// right sides.
    /// </summary>
    /// <returns>True when anything changed.</returns>
    public bool EditDetails(TradeStyle? style, Price? plannedEntry, string? setup, string? notes, Rating? rating, DateTimeOffset nowUtc)
    {
        EnsureNotDeleted();
        EnsureText(setup, notes);

        var newEntry = plannedEntry?.Value;
        if (newEntry != PlannedEntryPrice)
        {
            var reference = newEntry ?? Replay(States()).FirstEntryPrice;
            if (InitialStop is { } stop)
            {
                EnsureStopSide(stop.Price, reference);
            }

            CheckTargets(
                Direction,
                _targets.Select(t => new TargetInput(t.Number, Price.Create(t.Price), TargetPercent.Create(t.Percent))).ToList(),
                TradeTarget.MaxNumber,
                reference);
        }

        var newSetup = TradeText.Clean(setup);
        var newNotes = TradeText.Clean(notes);
        var newRating = rating?.Value;
        var newStyle = style ?? Style;
        var newStyleSetByUser = StyleSetByUser || style is not null;

        var changed = newEntry != PlannedEntryPrice
            || !string.Equals(newSetup, Setup, StringComparison.Ordinal)
            || !string.Equals(newNotes, Notes, StringComparison.Ordinal)
            || newRating != Rating
            || newStyle != Style
            || newStyleSetByUser != StyleSetByUser;
        if (!changed)
        {
            return false;
        }

        PlannedEntryPrice = newEntry;
        Setup = newSetup;
        Notes = newNotes;
        Rating = newRating;
        Style = newStyle;
        StyleSetByUser = newStyleSetByUser;
        if (!StyleSetByUser)
        {
            Style = TradeStyleRule.Automatic(OpenedAtUtc, ClosedAtUtc);
        }

        UpdatedAtUtc = nowUtc;
        return true;
    }

    // ------------------------------------------------------------------ delete and restore

    public void Delete(Guid byUserId, DateTimeOffset nowUtc)
    {
        EnsureNotDeleted();
        if (byUserId == Guid.Empty)
        {
            throw new DomainException("The user deleting the trade is required.");
        }

        IsDeleted = true;
        DeletedAtUtc = nowUtc;
        DeletedByUserId = byUserId;
        UpdatedAtUtc = nowUtc;
    }

    public void Restore(DateTimeOffset nowUtc)
    {
        if (!IsDeleted)
        {
            throw new DomainException("Only a deleted trade can be restored.");
        }

        IsDeleted = false;
        DeletedAtUtc = null;
        DeletedByUserId = null;
        UpdatedAtUtc = nowUtc;
    }

    // ------------------------------------------------------------------ rules shared with the Application layer

    /// <summary>Checks a stop price against the entry: below it for a long, above it for a short.</summary>
    /// <returns>A user-facing message, or null when the stop is on the losing side.</returns>
    public static string? CheckStopSide(TradeDirection direction, decimal stop, decimal? referenceEntry)
    {
        if (referenceEntry is not { } entry)
        {
            return "Add a planned entry or a first fill before setting a stop.";
        }

        var entryText = entry.ToString("0.####", CultureInfo.InvariantCulture);
        return direction switch
        {
            TradeDirection.Long when stop >= entry => $"For a long trade the initial stop must be below the entry ({entryText}).",
            TradeDirection.Short when stop <= entry => $"For a short trade the initial stop must be above the entry ({entryText}).",
            _ => null,
        };
    }

    /// <summary>Checks a target price against the entry: above it for a long, below it for a short.</summary>
    public static string? CheckTargetSide(TradeDirection direction, int number, decimal target, decimal? referenceEntry)
    {
        if (referenceEntry is not { } entry)
        {
            return "Add a planned entry or a first fill before setting targets.";
        }

        var entryText = entry.ToString("0.####", CultureInfo.InvariantCulture);
        return direction switch
        {
            TradeDirection.Long when target <= entry => $"T{number} must be above the entry ({entryText}) for a long trade.",
            TradeDirection.Short when target >= entry => $"T{number} must be below the entry ({entryText}) for a short trade.",
            _ => null,
        };
    }

    /// <summary>Checks target rows without changing anything: row count, completeness, sum and sides.</summary>
    /// <returns>The filled rows by number.</returns>
    /// <exception cref="DomainException">A row breaks a rule; the message names the row.</exception>
    public static IReadOnlyDictionary<int, (decimal Price, decimal Percent)> CheckTargets(
        TradeDirection direction, IReadOnlyList<TargetInput> rows, int allowedRows, decimal? referenceEntry)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var allowed = Math.Clamp(allowedRows, TradeTarget.MinNumber, TradeTarget.MaxNumber);
        if (rows.Select(r => r.Number).Distinct().Count() != rows.Count)
        {
            throw new DomainException("Each target number can only be used once.");
        }

        if (rows.Any(r => r.Number < TradeTarget.MinNumber || r.Number > allowed))
        {
            throw new DomainException(allowed == 1 ? "This trade can have 1 target." : $"This trade can have at most {allowed} targets.");
        }

        var filled = new SortedDictionary<int, (decimal Price, decimal Percent)>();
        foreach (var row in rows.OrderBy(r => r.Number))
        {
            if (row.IsBlank)
            {
                continue;
            }

            if (row.Price is null || row.Percent is null)
            {
                throw new DomainException($"T{row.Number} needs both a price and a %.");
            }

            filled[row.Number] = (row.Price.Value, row.Percent.Value);
        }

        var total = filled.Values.Sum(v => v.Percent);
        if (total > 100m)
        {
            throw new DomainException(string.Create(CultureInfo.InvariantCulture, $"Target %s add up to {total:0.##}%, which is more than 100%."));
        }

        foreach (var (number, (price, _)) in filled)
        {
            if (CheckTargetSide(direction, number, price, referenceEntry) is { } error)
            {
                throw new DomainException(error);
            }
        }

        return filled;
    }

    // ------------------------------------------------------------------ helpers

    internal IEnumerable<FillState> States() => _fills.Select(State);

    private static FillState State(TradeFill f) => new(f.Side, f.Quantity, f.Price, f.Fees, f.ExecutedAtUtc, f.Sequence, f.Reason);

    private ReplayResult Replay(IEnumerable<FillState> states) => TradeReplay.Run(Direction, states, Contract);

    private TradeFill Append(FillSide side, decimal quantity, decimal price, decimal fees, DateTimeOffset executedAtUtc, DateTimeOffset nowUtc, FillReason reason)
    {
        var sequence = NextFillSequence();
        var states = States().Append(new FillState(side, quantity, price, fees, executedAtUtc.ToUniversalTime(), sequence, reason));
        var result = Replay(states);

        var fill = new TradeFill(this, sequence, side, quantity, price, fees, executedAtUtc, nowUtc, reason);
        _fills.Add(fill);
        Apply(result, nowUtc);
        return fill;
    }

    private void EnsureQuantity(decimal quantity)
    {
        if (IsOption && ContractQuantity.Check(quantity) is { } error)
        {
            throw new DomainException(error);
        }
    }

    /// <summary>A stock fill is always a Trade; an option exit can also be Exercised (long) or Assigned (short); Expired only by <see cref="CloseAsExpired"/>.</summary>
    private void EnsureReason(FillSide side, FillReason reason)
    {
        if (reason == FillReason.Trade)
        {
            return;
        }

        if (!Enum.IsDefined(reason))
        {
            throw new DomainException("Choose a reason for the fill.");
        }

        if (!IsOption)
        {
            throw new DomainException(StockReasonMessage);
        }

        switch (reason)
        {
            case FillReason.Expired:
                throw new DomainException(UseCloseAsExpiredMessage);
            case FillReason.Exercised when Direction != TradeDirection.Long:
                throw new DomainException(ExerciseLongOnlyMessage);
            case FillReason.Assigned when Direction != TradeDirection.Short:
                throw new DomainException(AssignmentShortOnlyMessage);
            default:
                if (side != ExitSide)
                {
                    throw new DomainException("Exercise and assignment close a position, so they're only for an exit.");
                }

                break;
        }
    }

    private void Apply(ReplayResult result, DateTimeOffset nowUtc)
    {
        Status = result.Status;
        OpenedAtUtc = result.OpenedAtUtc;
        ClosedAtUtc = result.ClosedAtUtc;
        if (!StyleSetByUser)
        {
            Style = TradeStyleRule.Automatic(OpenedAtUtc, ClosedAtUtc);
        }

        UpdatedAtUtc = nowUtc;
    }

    private void Touch(DateTimeOffset nowUtc) => UpdatedAtUtc = nowUtc;

    private void SetContract(OptionContract contract)
    {
        OptionType = contract.Type;
        StrikePrice = contract.Strike.Value;
        ExpirationDate = contract.Expiration.Value;
        Multiplier = contract.Multiplier.Value;
    }

    private static void EnsureInstrument(InstrumentType instrument, OptionContract? contract)
    {
        switch (instrument)
        {
            case InstrumentType.Stock when contract is not null:
                throw new DomainException("A stock trade has no option contract.");
            case InstrumentType.Option when contract is null:
                throw new DomainException("An option trade needs its contract: call or put, strike, expiration and multiplier.");
            case InstrumentType.Stock or InstrumentType.Option:
                return;
            default:
                throw new DomainException("Choose stock or option.");
        }
    }

    private TradeFill FindFill(Guid fillId) =>
        _fills.FirstOrDefault(f => f.Id == fillId) ?? throw new DomainException("This fill no longer exists.");

    private TradeScreenshot FindScreenshot(Guid screenshotId) =>
        _screenshots.FirstOrDefault(s => s.Id == screenshotId) ?? throw new DomainException(TradeScreenshot.NotFoundMessage);

    private static bool Renumber(IReadOnlyList<TradeScreenshot> ordered)
    {
        var changed = false;
        for (var i = 0; i < ordered.Count; i++)
        {
            changed |= ordered[i].SetSequence(i);
        }

        return changed;
    }

    private int NextFillSequence() => _fills.Count == 0 ? 1 : _fills.Max(f => f.Sequence) + 1;

    private int NextStopSequence() => _stops.Count == 0 ? 1 : _stops.Max(s => s.Sequence) + 1;

    private void EnsureStopSide(decimal stop, decimal? reference)
    {
        if (CheckStopSide(Direction, stop, reference) is { } error)
        {
            throw new DomainException(error);
        }
    }

    private static void EnsureFees(decimal fees)
    {
        if (TradeJournal.Domain.Trades.Fees.Check(fees) is { } error)
        {
            throw new DomainException(error);
        }
    }

    private static void EnsureNotInFuture(DateTimeOffset executedAtUtc, DateTimeOffset nowUtc)
    {
        if (executedAtUtc > nowUtc + FutureFillTolerance)
        {
            throw new DomainException("The fill time can't be in the future.");
        }
    }

    private static void EnsureText(string? setup, string? notes)
    {
        if ((TradeText.CheckSetup(setup) ?? TradeText.CheckNotes(notes)) is { } error)
        {
            throw new DomainException(error);
        }
    }

    private void EnsureNotDeleted()
    {
        if (IsDeleted)
        {
            throw new DomainException("A deleted trade can't be changed.");
        }
    }
}
