using TradeJournal.Domain.Auditing;
using TradeJournal.Domain.Common;

namespace TradeJournal.Domain.Users;

/// <summary>Per-user preferences. "Hide dollar amounts" is enforced on the server.</summary>
public sealed class UserPreferences : IAuditable, IOwnedByUser
{
    private UserPreferences()
    {
    }

    public UserPreferences(Guid userId)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("A user id is required.", nameof(userId));
        }

        UserId = userId;
    }

    public Guid UserId { get; private set; }

    public bool HideDollarAmounts { get; private set; }

    public Guid OwnerUserId => UserId;

    public void SetHideDollarAmounts(bool hide) => HideDollarAmounts = hide;
}
