using TradeJournal.Domain.Common;

namespace TradeJournal.Domain.Journal;

/// <summary>
/// A tag or mistake name: trimmed, 1 to <see cref="MaxLength"/> characters, no control characters. Names are unique per
/// user and kind ignoring case, so <see cref="Normalized"/> (the upper-invariant form) is what uniqueness and matching use.
/// </summary>
public sealed record LabelName
{
    public const int MaxLength = 40;

    public const string RequiredMessage = "A tag or mistake name is required.";

    public const string ControlCharactersMessage = "A tag or mistake name can't contain control characters.";

    public static readonly string TooLongMessage = $"A tag or mistake name can't be longer than {MaxLength} characters.";

    private LabelName(string value) => Value = value;

    public string Value { get; }

    /// <summary>The form used for uniqueness and matching: trimmed and upper-cased (invariant).</summary>
    public string Normalized => Normalize(Value);

    /// <exception cref="DomainException">The name breaks a rule; the message says which.</exception>
    public static LabelName Create(string? value) =>
        Check(value) is { } error ? throw new DomainException(error) : new LabelName(value!.Trim());

    /// <returns>A user-facing message, or null when the name is valid.</returns>
    public static string? Check(string? value)
    {
        var trimmed = value?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
        {
            return RequiredMessage;
        }

        if (trimmed.Length > MaxLength)
        {
            return TooLongMessage;
        }

        return trimmed.Any(char.IsControl) ? ControlCharactersMessage : null;
    }

    /// <summary>Trimmed and upper-cased (invariant), for comparing names typed by the user with stored ones.</summary>
    public static string Normalize(string? value) => (value ?? string.Empty).Trim().ToUpperInvariant();

    public override string ToString() => Value;
}
