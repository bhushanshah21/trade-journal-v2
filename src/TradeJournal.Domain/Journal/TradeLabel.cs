using TradeJournal.Domain.Auditing;
using TradeJournal.Domain.Common;

namespace TradeJournal.Domain.Journal;

/// <summary>
/// One of a user's own tags or mistakes. Each user has their own list, and a name is unique per user and kind ignoring
/// case. The kind and the owner never change. Labels are hard-deleted; deleting one removes it from every trade first.
/// </summary>
public sealed class TradeLabel : IAuditable, IOwnedByUser
{
    private TradeLabel()
    {
    }

    public TradeLabel(Guid ownerUserId, LabelKind kind, LabelName name, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (ownerUserId == Guid.Empty)
        {
            throw new DomainException("A tag or mistake needs an owner.");
        }

        if (!Enum.IsDefined(kind))
        {
            throw new DomainException("Choose tag or mistake.");
        }

        Id = Guid.CreateVersion7(nowUtc);
        OwnerUserId = ownerUserId;
        Kind = kind;
        Name = name.Value;
        NormalizedName = name.Normalized;
        CreatedAtUtc = nowUtc;
        UpdatedAtUtc = nowUtc;
    }

    public Guid Id { get; private set; }

    public Guid OwnerUserId { get; private set; }

    public LabelKind Kind { get; private set; }

    public string Name { get; private set; } = string.Empty;

    /// <summary>The upper-invariant form of <see cref="Name"/>, unique per owner and kind.</summary>
    public string NormalizedName { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    /// <summary>Renames the label; a change of case only counts as a change. Uniqueness is checked by the caller and the database.</summary>
    /// <returns>True when the name changed.</returns>
    public bool Rename(LabelName name, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (string.Equals(name.Value, Name, StringComparison.Ordinal))
        {
            return false;
        }

        Name = name.Value;
        NormalizedName = name.Normalized;
        UpdatedAtUtc = nowUtc;
        return true;
    }
}
