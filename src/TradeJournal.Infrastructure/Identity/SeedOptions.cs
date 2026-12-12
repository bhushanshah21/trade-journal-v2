namespace TradeJournal.Infrastructure.Identity;

/// <summary>Bound from the "Seed" section (user-secrets or environment variables, never the repo).</summary>
public sealed class SeedOptions
{
    public const string SectionName = "Seed";

    public string? AdminEmail { get; set; }

    public string? AdminPassword { get; set; }
}
