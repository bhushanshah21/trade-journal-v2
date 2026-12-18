using TradeJournal.Domain.Common;

namespace TradeJournal.Domain.Journal;

/// <summary>An optional screenshot caption: trimmed, up to <see cref="MaxLength"/> characters. Blank means no caption.</summary>
public sealed record ScreenshotCaption
{
    public const int MaxLength = 200;

    public static readonly string TooLongMessage = $"A caption can't be longer than {MaxLength} characters.";

    private ScreenshotCaption(string value) => Value = value;

    public string Value { get; }

    /// <returns>The caption, or null when <paramref name="value"/> is blank.</returns>
    /// <exception cref="DomainException">The caption is too long.</exception>
    public static ScreenshotCaption? CreateOptional(string? value)
    {
        if (Check(value) is { } error)
        {
            throw new DomainException(error);
        }

        return string.IsNullOrWhiteSpace(value) ? null : new ScreenshotCaption(value.Trim());
    }

    /// <returns>A user-facing message, or null when the caption is valid (blank included).</returns>
    public static string? Check(string? value) =>
        (value?.Trim().Length ?? 0) > MaxLength ? TooLongMessage : null;

    public override string ToString() => Value;
}
