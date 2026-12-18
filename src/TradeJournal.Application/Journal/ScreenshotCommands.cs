using System.Security.Cryptography;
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

/// <summary>A screenshot on a trade. The image itself is read from <see cref="Url"/>; size and hash aren't sent.</summary>
public sealed record ScreenshotDto(Guid Id, ScreenshotFormat Format, string? Caption, DateTimeOffset UploadedAtUtc, string Url)
{
    /// <summary>The address the screenshot endpoint serves the image at.</summary>
    public static string UrlFor(Guid tradeId, Guid screenshotId) => $"/trades/{tradeId}/screenshots/{screenshotId}";

    public static ScreenshotDto From(TradeScreenshot screenshot)
    {
        ArgumentNullException.ThrowIfNull(screenshot);
        return new ScreenshotDto(screenshot.Id, screenshot.Format, screenshot.Caption, screenshot.UploadedAtUtc, UrlFor(screenshot.TradeId, screenshot.Id));
    }
}

/// <summary>A screenshot's image, with the content type from its detected format and a fixed file name.</summary>
public sealed record ScreenshotFile(byte[] Bytes, string ContentType, string FileName);

/// <summary>
/// Adds a screenshot to one of the signed-in user's trades. At most 5 MB + 1 byte of <see cref="Content"/> is read, so a
/// bigger file is refused without reading it all; the format comes from the file's first bytes (PNG, JPEG or WebP), never
/// its name. The metadata and the bytes are saved together. Returns the screenshot's id.
/// </summary>
public sealed record AddScreenshotCommand(Guid TradeId, Stream Content, long Length, string? Caption, uint Version) : IRequest<Guid>;

public sealed class AddScreenshotValidator : AbstractValidator<AddScreenshotCommand>
{
    public AddScreenshotValidator()
    {
        RuleFor(c => c.TradeId).NotEmpty();
        RuleFor(c => c.Content).NotNull();
        ScreenshotRules.Caption(RuleFor(c => c.Caption));
    }
}

public sealed class AddScreenshotHandler(ICurrentUser currentUser, ITradeRepository trades, IDateTimeProvider clock)
    : IRequestHandler<AddScreenshotCommand, Guid>
{
    public async Task<Guid> Handle(AddScreenshotCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Length > TradeScreenshot.MaxSizeBytes)
        {
            throw new BusinessRuleException(JournalMessages.TooBig);
        }

        var trade = await TradeLoad.ForUpdateAsync(currentUser, trades, request.TradeId, request.Version, cancellationToken).ConfigureAwait(false);
        if (trade.Screenshots.Count >= TradeScreenshot.MaxPerTrade)
        {
            throw new BusinessRuleException(JournalMessages.TooManyScreenshots);
        }

        var bytes = await ScreenshotRules.ReadAsync(request.Content, cancellationToken).ConfigureAwait(false);
        var format = ScreenshotFormatDetector.Detect(bytes) ?? throw new BusinessRuleException(JournalMessages.WrongFormat);
        var sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes));
        var screenshot = TradeRules.Domain(
            () => trade.AddScreenshot(format, bytes.Length, sha256, ScreenshotCaption.CreateOptional(request.Caption), clock.UtcNow),
            amountsHidden: false);
        trades.AddScreenshotContent(new TradeScreenshotContent(screenshot, bytes));
        await trades.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return screenshot.Id;
    }
}

/// <summary>Sets or clears (null or blank) a screenshot's caption.</summary>
public sealed record UpdateScreenshotCaptionCommand(Guid TradeId, Guid ScreenshotId, string? Caption, uint Version) : IRequest<Unit>;

public sealed class UpdateScreenshotCaptionValidator : AbstractValidator<UpdateScreenshotCaptionCommand>
{
    public UpdateScreenshotCaptionValidator()
    {
        RuleFor(c => c.TradeId).NotEmpty();
        RuleFor(c => c.ScreenshotId).NotEmpty();
        ScreenshotRules.Caption(RuleFor(c => c.Caption));
    }
}

public sealed class UpdateScreenshotCaptionHandler(ICurrentUser currentUser, ITradeRepository trades, IDateTimeProvider clock)
    : IRequestHandler<UpdateScreenshotCaptionCommand, Unit>
{
    public async Task<Unit> Handle(UpdateScreenshotCaptionCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var trade = await ScreenshotRules.LoadAsync(currentUser, trades, request.TradeId, request.ScreenshotId, request.Version, cancellationToken).ConfigureAwait(false);
        var changed = trade.EditScreenshotCaption(request.ScreenshotId, ScreenshotCaption.CreateOptional(request.Caption), clock.UtcNow);
        return await TradeLoad.SaveIfAsync(trades, changed, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Moves a screenshot to a new place in the trade's order (0 is first).</summary>
public sealed record MoveScreenshotCommand(Guid TradeId, Guid ScreenshotId, int NewIndex, uint Version) : IRequest<Unit>;

public sealed class MoveScreenshotValidator : AbstractValidator<MoveScreenshotCommand>
{
    public MoveScreenshotValidator()
    {
        RuleFor(c => c.TradeId).NotEmpty();
        RuleFor(c => c.ScreenshotId).NotEmpty();
        RuleFor(c => c.NewIndex).InclusiveBetween(0, TradeScreenshot.MaxPerTrade - 1);
    }
}

public sealed class MoveScreenshotHandler(ICurrentUser currentUser, ITradeRepository trades, IDateTimeProvider clock)
    : IRequestHandler<MoveScreenshotCommand, Unit>
{
    public async Task<Unit> Handle(MoveScreenshotCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var trade = await ScreenshotRules.LoadAsync(currentUser, trades, request.TradeId, request.ScreenshotId, request.Version, cancellationToken).ConfigureAwait(false);
        var changed = TradeRules.Domain(() => trade.MoveScreenshot(request.ScreenshotId, request.NewIndex, clock.UtcNow), amountsHidden: false);
        return await TradeLoad.SaveIfAsync(trades, changed, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Deletes a screenshot and its bytes; the rest close up the order.</summary>
public sealed record DeleteScreenshotCommand(Guid TradeId, Guid ScreenshotId, uint Version) : IRequest<Unit>;

public sealed class DeleteScreenshotValidator : AbstractValidator<DeleteScreenshotCommand>
{
    public DeleteScreenshotValidator()
    {
        RuleFor(c => c.TradeId).NotEmpty();
        RuleFor(c => c.ScreenshotId).NotEmpty();
    }
}

public sealed class DeleteScreenshotHandler(ICurrentUser currentUser, ITradeRepository trades, IDateTimeProvider clock)
    : IRequestHandler<DeleteScreenshotCommand, Unit>
{
    public async Task<Unit> Handle(DeleteScreenshotCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var trade = await ScreenshotRules.LoadAsync(currentUser, trades, request.TradeId, request.ScreenshotId, request.Version, cancellationToken).ConfigureAwait(false);

        // The bytes go with the metadata row (ON DELETE CASCADE), in the same transaction.
        trade.RemoveScreenshot(request.ScreenshotId, clock.UtcNow);
        await trades.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Unit.Value;
    }
}

/// <summary>
/// One of the signed-in user's screenshots, on one of their active trades. A missing screenshot, another user's, or one on
/// a deleted trade is "not found".
/// </summary>
public sealed record GetMyScreenshotQuery(Guid TradeId, Guid ScreenshotId) : IRequest<ScreenshotFile>;

public sealed class GetMyScreenshotHandler(ICurrentUser currentUser, ITradeRepository trades)
    : IRequestHandler<GetMyScreenshotQuery, ScreenshotFile>
{
    public async Task<ScreenshotFile> Handle(GetMyScreenshotQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var owner = currentUser.RequireUserId();
        var trade = await trades.GetForOwnerAsync(request.TradeId, owner, includeDeleted: false, cancellationToken).ConfigureAwait(false);
        var screenshot = trade?.Screenshots.FirstOrDefault(s => s.Id == request.ScreenshotId)
            ?? throw new NotFoundException(JournalMessages.ScreenshotNotFound);
        var content = await trades.GetScreenshotContentAsync(screenshot.Id, owner, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException(JournalMessages.ScreenshotNotFound);
        return new ScreenshotFile(
            content.Bytes,
            ScreenshotFormatDetector.ContentType(screenshot.Format),
            $"screenshot.{ScreenshotFormatDetector.Extension(screenshot.Format)}");
    }
}

internal static class ScreenshotRules
{
    private const int ChunkSize = 81_920;

    public static void Caption<T>(IRuleBuilderInitial<T, string?> rule) =>
        rule.Custom((value, context) =>
        {
            if (ScreenshotCaption.Check(value) is { } error)
            {
                context.AddFailure(error);
            }
        });

    /// <summary>The owner's active trade, checked against the version, holding that screenshot.</summary>
    public static async Task<Trade> LoadAsync(
        ICurrentUser currentUser, ITradeRepository trades, Guid tradeId, Guid screenshotId, uint version, CancellationToken cancellationToken)
    {
        var trade = await TradeLoad.ForUpdateAsync(currentUser, trades, tradeId, version, cancellationToken).ConfigureAwait(false);
        return trade.HasScreenshot(screenshotId) ? trade : throw new NotFoundException(JournalMessages.ScreenshotNotFound);
    }

    /// <summary>Reads the upload, stopping as soon as it passes 5 MB (whatever length the caller claimed).</summary>
    public static async Task<byte[]> ReadAsync(Stream content, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[ChunkSize];
        int read;
        while ((read = await content.ReadAsync(chunk.AsMemory(0, (int)Math.Min(ChunkSize, TradeScreenshot.MaxSizeBytes + 1 - buffer.Length)), cancellationToken).ConfigureAwait(false)) > 0)
        {
            buffer.Write(chunk, 0, read);
            if (buffer.Length > TradeScreenshot.MaxSizeBytes)
            {
                throw new BusinessRuleException(JournalMessages.TooBig);
            }
        }

        return buffer.Length == 0 ? throw new BusinessRuleException(TradeScreenshot.EmptyMessage) : buffer.ToArray();
    }
}
