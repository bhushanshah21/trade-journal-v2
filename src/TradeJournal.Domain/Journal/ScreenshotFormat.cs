namespace TradeJournal.Domain.Journal;

/// <summary>The image formats a screenshot can be: detected from the file's first bytes, never from its name.</summary>
public enum ScreenshotFormat
{
    Png,
    Jpeg,
    WebP,
}

/// <summary>Tells PNG, JPEG and WebP apart by their first bytes. Pure; anything else is not a screenshot.</summary>
public static class ScreenshotFormatDetector
{
    /// <summary>How many leading bytes <see cref="Detect"/> needs to tell every format apart.</summary>
    public const int HeaderLength = 12;

    private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private static ReadOnlySpan<byte> JpegSignature => [0xFF, 0xD8, 0xFF];

    private static ReadOnlySpan<byte> Riff => "RIFF"u8;

    private static ReadOnlySpan<byte> WebP => "WEBP"u8;

    /// <returns>The format, or null when the bytes are not a PNG, JPEG or WebP image.</returns>
    public static ScreenshotFormat? Detect(ReadOnlySpan<byte> header)
    {
        if (Matches(header, 0, PngSignature))
        {
            return ScreenshotFormat.Png;
        }

        if (Matches(header, 0, JpegSignature))
        {
            return ScreenshotFormat.Jpeg;
        }

        if (Matches(header, 0, Riff) && Matches(header, 8, WebP))
        {
            return ScreenshotFormat.WebP;
        }

        return null;
    }

    // A plain loop rather than MemoryExtensions, so the Domain needs nothing beyond the base library.
    private static bool Matches(ReadOnlySpan<byte> data, int offset, ReadOnlySpan<byte> signature)
    {
        if (data.Length < offset + signature.Length)
        {
            return false;
        }

        for (var i = 0; i < signature.Length; i++)
        {
            if (data[offset + i] != signature[i])
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The MIME type sent with the image.</summary>
    public static string ContentType(ScreenshotFormat format) => format switch
    {
        ScreenshotFormat.Png => "image/png",
        ScreenshotFormat.Jpeg => "image/jpeg",
        ScreenshotFormat.WebP => "image/webp",
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, "Unknown screenshot format."),
    };

    /// <summary>The file extension for the format, without the dot.</summary>
    public static string Extension(ScreenshotFormat format) => format switch
    {
        ScreenshotFormat.Png => "png",
        ScreenshotFormat.Jpeg => "jpg",
        ScreenshotFormat.WebP => "webp",
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, "Unknown screenshot format."),
    };
}
