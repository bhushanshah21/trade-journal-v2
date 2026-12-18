using FluentValidation;
using TradeJournal.Application.Abstractions;
using TradeJournal.Application.Auditing;
using TradeJournal.Application.Exceptions;
using TradeJournal.Application.Messaging;
using TradeJournal.Application.Portfolios;
using TradeJournal.Application.Trades;
using TradeJournal.Domain.Journal;
using TradeJournal.Domain.Trades;

namespace TradeJournal.Application.Journal;

/// <summary>
/// Replaces the tags and mistakes on one of the signed-in user's trades. Each name is matched to the user's existing label
/// of that kind ignoring case and surrounding spaces; a name that doesn't exist yet is created, in the same save as the
/// trade. Nothing is written when the set doesn't change.
/// </summary>
public sealed record SetTradeLabelsCommand(Guid TradeId, IReadOnlyList<string> TagNames, IReadOnlyList<string> MistakeNames, uint Version) : IRequest<Unit>;

public sealed class SetTradeLabelsValidator : AbstractValidator<SetTradeLabelsCommand>
{
    public SetTradeLabelsValidator()
    {
        RuleFor(c => c.TradeId).NotEmpty();
        LabelRules.Names(this, c => c.TagNames, c => c.MistakeNames);
    }
}

public sealed class SetTradeLabelsHandler(ICurrentUser currentUser, ITradeRepository trades, ITradeLabelRepository labels, IDateTimeProvider clock)
    : IRequestHandler<SetTradeLabelsCommand, Unit>
{
    public async Task<Unit> Handle(SetTradeLabelsCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var trade = await TradeLoad.ForUpdateAsync(currentUser, trades, request.TradeId, request.Version, cancellationToken).ConfigureAwait(false);
        var now = clock.UtcNow;
        var (all, created) = await LabelRules.ResolveAsync(labels, trade.OwnerUserId, request.TagNames, request.MistakeNames, now, cancellationToken)
            .ConfigureAwait(false);
        var changed = TradeRules.Domain(() => trade.SetLabels(all, now), amountsHidden: false);
        trades.AddLabels(created);
        return await TradeLoad.SaveIfAsync(trades, changed, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Renames one of the signed-in user's tags or mistakes; every trade using it shows the new name.</summary>
public sealed record RenameLabelCommand(Guid Id, string Name) : IRequest<Unit>;

public sealed class RenameLabelValidator : AbstractValidator<RenameLabelCommand>
{
    public RenameLabelValidator()
    {
        RuleFor(c => c.Id).NotEmpty();
        RuleFor(c => c.Name).Custom((value, context) =>
        {
            if (LabelName.Check(value) is { } error)
            {
                context.AddFailure(error);
            }
        });
    }
}

public sealed class RenameLabelHandler(ICurrentUser currentUser, ITradeLabelRepository labels, IDateTimeProvider clock)
    : IRequestHandler<RenameLabelCommand, Unit>
{
    public async Task<Unit> Handle(RenameLabelCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var owner = currentUser.RequireUserId();
        var name = LabelName.Create(request.Name);
        var label = await labels.GetForUpdateAsync(request.Id, owner, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException(JournalMessages.LabelNotFound);
        var taken = await labels.FindByNameAsync(owner, label.Kind, name.Normalized, cancellationToken).ConfigureAwait(false);
        if (taken is not null && taken.Id != label.Id)
        {
            throw new BusinessRuleException(JournalMessages.NameTaken(label.Kind, taken.Name));
        }

        if (label.Rename(name, clock.UtcNow))
        {
            await labels.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return Unit.Value;
    }
}

/// <summary>Deletes one of the signed-in user's tags or mistakes, removing it from every trade first.</summary>
public sealed record DeleteLabelCommand(Guid Id) : IRequest<Unit>;

public sealed class DeleteLabelValidator : AbstractValidator<DeleteLabelCommand>
{
    public DeleteLabelValidator() => RuleFor(c => c.Id).NotEmpty();
}

public sealed class DeleteLabelHandler(ICurrentUser currentUser, ITradeLabelRepository labels)
    : IRequestHandler<DeleteLabelCommand, Unit>
{
    public async Task<Unit> Handle(DeleteLabelCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var owner = currentUser.RequireUserId();
        var label = await labels.GetForUpdateAsync(request.Id, owner, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException(JournalMessages.LabelNotFound);
        await labels.RemoveAsync(label, cancellationToken).ConfigureAwait(false);
        await labels.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Unit.Value;
    }
}

/// <summary>The signed-in user's tags and mistakes (of one kind, or both), by kind then name, with their trade counts.</summary>
public sealed record ListMyLabelsQuery(LabelKind? Kind = null) : IRequest<IReadOnlyList<TradeLabelDto>>;

public sealed class ListMyLabelsValidator : AbstractValidator<ListMyLabelsQuery>
{
    public ListMyLabelsValidator() => RuleFor(q => q.Kind).IsInEnum();
}

public sealed class ListMyLabelsHandler(ICurrentUser currentUser, ITradeLabelRepository labels)
    : IRequestHandler<ListMyLabelsQuery, IReadOnlyList<TradeLabelDto>>
{
    public async Task<IReadOnlyList<TradeLabelDto>> Handle(ListMyLabelsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var owner = currentUser.RequireUserId();
        var usage = await labels.ListForOwnerAsync(owner, request.Kind, cancellationToken).ConfigureAwait(false);
        return usage.Select(u => new TradeLabelDto(u.Label.Id, u.Label.Kind, u.Label.Name, u.TradeCount)).ToList();
    }
}

/// <summary>The setups on the signed-in user's active trades, one spelling each ignoring case, for suggestions.</summary>
public sealed record ListMySetupsQuery : IRequest<IReadOnlyList<string>>;

public sealed class ListMySetupsHandler(ICurrentUser currentUser, ITradeRepository trades)
    : IRequestHandler<ListMySetupsQuery, IReadOnlyList<string>>
{
    public Task<IReadOnlyList<string>> Handle(ListMySetupsQuery request, CancellationToken cancellationToken) =>
        trades.SetupsForOwnerAsync(currentUser.RequireUserId(), cancellationToken);
}

/// <summary>Validation and find-or-create for the label names a trade is saved with.</summary>
internal static class LabelRules
{
    public const string LabelsField = "Labels";

    /// <summary>
    /// Each name is a valid <see cref="LabelName"/> (failures name the field and index, like <c>TagNames[1]</c>), and the
    /// distinct tags and mistakes together are at most <see cref="Trade.MaxLabels"/> (a failure on <see cref="LabelsField"/>).
    /// </summary>
    public static void Names<T>(AbstractValidator<T> validator, Func<T, IReadOnlyList<string>?> tags, Func<T, IReadOnlyList<string>?> mistakes)
    {
        validator.RuleFor(c => c).Custom((command, context) =>
        {
            var tagNames = tags(command) ?? [];
            var mistakeNames = mistakes(command) ?? [];
            foreach (var (field, names) in new[] { ("TagNames", tagNames), ("MistakeNames", mistakeNames) })
            {
                for (var i = 0; i < names.Count; i++)
                {
                    if (LabelName.Check(names[i]) is { } error)
                    {
                        context.AddFailure($"{field}[{i}]", error);
                    }
                }
            }

            if (DistinctCount(tagNames) + DistinctCount(mistakeNames) > Trade.MaxLabels)
            {
                context.AddFailure(LabelsField, JournalMessages.TooManyLabels);
            }
        });
    }

    /// <summary>
    /// The owner's labels for these names, creating the missing ones (not yet stored: the caller adds them to the trade's
    /// unit of work). Names are matched by <see cref="LabelName.Normalized"/>; the first spelling of a new name is kept.
    /// </summary>
    public static async Task<(IReadOnlyList<TradeLabel> All, IReadOnlyList<TradeLabel> Created)> ResolveAsync(
        ITradeLabelRepository labels,
        Guid ownerUserId,
        IReadOnlyList<string>? tagNames,
        IReadOnlyList<string>? mistakeNames,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var all = new List<TradeLabel>();
        var created = new List<TradeLabel>();
        foreach (var (kind, names) in new[] { (LabelKind.Tag, tagNames), (LabelKind.Mistake, mistakeNames) })
        {
            var wanted = (names ?? [])
                .Select(LabelName.Create)
                .DistinctBy(n => n.Normalized, StringComparer.Ordinal)
                .ToList();
            if (wanted.Count == 0)
            {
                continue;
            }

            var existing = await labels.FindByNamesAsync(ownerUserId, kind, wanted.Select(n => n.Normalized).ToList(), cancellationToken).ConfigureAwait(false);
            var byName = existing.ToDictionary(l => l.NormalizedName, StringComparer.Ordinal);
            foreach (var name in wanted)
            {
                if (!byName.TryGetValue(name.Normalized, out var label))
                {
                    label = new TradeLabel(ownerUserId, kind, name, now);
                    created.Add(label);
                }

                all.Add(label);
            }
        }

        return (all, created);
    }

    private static int DistinctCount(IReadOnlyList<string> names) =>
        names.Where(n => LabelName.Check(n) is null).Select(LabelName.Normalize).Distinct(StringComparer.Ordinal).Count();
}
