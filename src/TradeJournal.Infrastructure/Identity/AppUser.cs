using Microsoft.AspNetCore.Identity;

namespace TradeJournal.Infrastructure.Identity;

/// <summary>Identity user with a Guid key. Audited as entity type "User"; secrets are never written to audit JSON.</summary>
public sealed class AppUser : IdentityUser<Guid>
{
}
