using TradeJournal.Domain.Auditing;
using TradeJournal.Domain.Common;
using TradeJournal.Domain.Trades;

namespace TradeJournal.Domain.Journal;

/// <summary>
/// A screenshot's metadata on a trade: format, size, SHA-256, caption and its place in the trade's order. The image
/// itself is a separate <see cref="TradeScreenshotContent"/> row, so loading a trade never loads the bytes and the audit
/// trail never holds them. Changed only through <see cref="Trade"/>.
/// </summary>
public sealed class TradeScreenshot : IAuditable, IOwnedByUser
{
    /// <summary>5 MB, the largest screenshot accepted.</summary>
    public const int MaxSizeBytes = 5 * 1024 * 1024;

    /// <summary>The most screenshots one trade can have.</summary>
    public const int MaxPerTrade = 10;

    public const string TooBigMessage = "A screenshot can't be bigger than 5 MB.";
    public const string EmptyMessage = "A screenshot can't be empty.";
    public const string TooManyMessage = "A trade can have up to 10 screenshots.";
    public const string WrongFormatMessage = "A screenshot must be a PNG, JPEG or WebP image.";
    public const string NotFoundMessage = "This screenshot no longer exists.";

    private TradeScreenshot()
    {
    }

    internal TradeScreenshot(Trade trade, int sequence, ScreenshotFormat format, int sizeBytes, string sha256, string? caption, DateTimeOffset nowUtc)
    {
        Id = Guid.CreateVersion7(nowUtc);
        TradeId = trade.Id;
        OwnerUserId = trade.OwnerUserId;
        Sequence = sequence;
        Format = format;
        SizeBytes = sizeBytes;
        Sha256 = sha256;
        Caption = caption;
        UploadedAtUtc = nowUtc;
    }

    public Guid Id { get; private set; }

    public Guid TradeId { get; private set; }

    /// <summary>Copied from the trade, so ownership checks and audit rows know whose screenshot this is.</summary>
    public Guid OwnerUserId { get; private set; }

    public ScreenshotFormat Format { get; private set; }

    public int SizeBytes { get; private set; }

    /// <summary>The SHA-256 of the image bytes, as 64 lower-case hex digits.</summary>
    public string Sha256 { get; private set; } = string.Empty;

    public string? Caption { get; private set; }

    public DateTimeOffset UploadedAtUtc { get; private set; }

    /// <summary>The screenshot's place in the trade's order, from 0.</summary>
    public int Sequence { get; private set; }

    /// <summary>True for 64 lower-case hex digits.</summary>
    public static bool IsSha256Hex(string? value) =>
        value is { Length: 64 } && value.All(c => c is (>= '0' and <= '9') or (>= 'a' and <= 'f'));

    internal bool SetCaption(string? caption)
    {
        if (string.Equals(caption, Caption, StringComparison.Ordinal))
        {
            return false;
        }

        Caption = caption;
        return true;
    }

    internal bool SetSequence(int sequence)
    {
        if (sequence == Sequence)
        {
            return false;
        }

        Sequence = sequence;
        return true;
    }
}

/// <summary>
/// A screenshot's image bytes, stored apart from its metadata and read only when the image itself is asked for. Not
/// audited: the bytes never go into audit JSON. Created with its <see cref="TradeScreenshot"/> in the same unit of work
/// and deleted with it (the database cascades the delete).
/// </summary>
public sealed class TradeScreenshotContent : IOwnedByUser
{
    private TradeScreenshotContent()
    {
    }

    public TradeScreenshotContent(TradeScreenshot screenshot, byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(screenshot);
        ArgumentNullException.ThrowIfNull(bytes);
        if (bytes.Length != screenshot.SizeBytes)
        {
            throw new DomainException("The screenshot's bytes don't match its size.");
        }

        ScreenshotId = screenshot.Id;
        OwnerUserId = screenshot.OwnerUserId;
        Bytes = bytes;
    }

    public Guid ScreenshotId { get; private set; }

    public Guid OwnerUserId { get; private set; }

#pragma warning disable CA1819 // The image is stored and served as one byte array.
    public byte[] Bytes { get; private set; } = [];
#pragma warning restore CA1819
}
