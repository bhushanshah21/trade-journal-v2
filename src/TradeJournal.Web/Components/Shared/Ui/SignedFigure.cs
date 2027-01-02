using System.Globalization;

namespace TradeJournal.Web.Components.Shared.Ui;

/// <summary>
/// How a profit or loss figure reads everywhere (docs/plans/ui-restyle.md): a <c>+</c> for profit, a true minus sign for a
/// loss, nothing for zero, with the rest of the wording and decimals from the page's format helpers. A figure that is hidden or
/// can't be worked out ("Hidden", a dash, "No stop") is left as it is.
/// </summary>
public static class SignedFigure
{
    public const char Minus = '\u2212';

    /// <summary>The figure with its sign, for example "+1,252.00", "USD +1,252.00", "+2.02R" or "−0.85%".</summary>
    public static string Text(string formatted, decimal? value)
    {
        ArgumentNullException.ThrowIfNull(formatted);
        if (value is not { } v || !HasDigit(formatted))
        {
            return formatted;
        }

        if (v < 0m)
        {
            var i = formatted.IndexOf('-', StringComparison.Ordinal);
            return i < 0 ? formatted : string.Concat(formatted.AsSpan(0, i), Minus.ToString(), formatted.AsSpan(i + 1));
        }

        if (v == 0m)
        {
            return formatted;
        }

        var first = FirstDigit(formatted);
        return formatted.Insert(first, "+");
    }

    /// <summary>The tone for a signed figure.</summary>
    public static Tone ToneOf(decimal? value) => value switch
    {
        > 0m => Tone.Profit,
        < 0m => Tone.Loss,
        _ => Tone.Neutral,
    };

    /// <summary>The figure as words for a screen reader, for example "profit 1,252.00 USD" or "loss 1.35R".</summary>
    public static string Spoken(string formatted, decimal? value)
    {
        ArgumentNullException.ThrowIfNull(formatted);
        if (value is not { } v || v == 0m || !HasDigit(formatted))
        {
            return formatted;
        }

        var unsigned = formatted.Replace("-", string.Empty, StringComparison.Ordinal).Trim();
        // "USD 1,252.00" reads better as "1,252.00 USD".
        var parts = unsigned.Split(' ', 2);
        if (parts.Length == 2 && parts[0].Length == 3 && parts[0].All(char.IsAsciiLetterUpper))
        {
            unsigned = string.Create(CultureInfo.InvariantCulture, $"{parts[1]} {parts[0]}");
        }

        return (v > 0m ? "profit " : "loss ") + unsigned;
    }

    private static bool HasDigit(string text) => text.Any(char.IsAsciiDigit);

    private static int FirstDigit(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            if (char.IsAsciiDigit(text[i]))
            {
                return i;
            }
        }

        return 0;
    }
}
