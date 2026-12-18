using Microsoft.AspNetCore.Diagnostics;
using Microsoft.Net.Http.Headers;
using TradeJournal.Application.Exceptions;
using TradeJournal.Application.Journal;
using TradeJournal.Application.Messaging;

namespace TradeJournal.Web.Infrastructure;

/// <summary>
/// Serves screenshot images to their owner. Ownership is checked in the Application layer; another user's screenshot, a
/// missing one or one on a deleted trade is 404, an anonymous request is 401 (not a login redirect). The response is never
/// cached, can't be sniffed as another type, and carries a fixed file name rather than the uploaded one.
/// </summary>
public static class ScreenshotEndpoints
{
    public const string Pattern = "/trades/{tradeId:guid}/screenshots/{screenshotId:guid}";

    public static IEndpointConventionBuilder MapScreenshotEndpoints(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapGet(Pattern, async (Guid tradeId, Guid screenshotId, IDispatcher dispatcher, HttpContext context, CancellationToken cancellationToken) =>
        {
            DisableStatusCodePages(context);
            ScreenshotFile file;
            try
            {
                file = await dispatcher.Send(new GetMyScreenshotQuery(tradeId, screenshotId), cancellationToken);
            }
            catch (NotFoundException)
            {
                return Results.NotFound();
            }
            catch (ForbiddenException)
            {
                return Results.StatusCode(StatusCodes.Status403Forbidden);
            }

            var headers = context.Response.Headers;
            headers.XContentTypeOptions = "nosniff";
            headers.CacheControl = "private, no-store";
            headers.ContentDisposition = new ContentDispositionHeaderValue("inline") { FileName = file.FileName }.ToString();
            return Results.Bytes(file.Bytes, file.ContentType);
        })
        .RequireAuthorization();

    /// <summary>True for a screenshot image address, which answers 401 to an anonymous request instead of redirecting to login.</summary>
    public static bool IsScreenshotPath(PathString path)
    {
        var segments = (path.Value ?? string.Empty).Split('/', StringSplitOptions.RemoveEmptyEntries);
        return segments.Length == 4
            && segments[0].Equals("trades", StringComparison.OrdinalIgnoreCase)
            && Guid.TryParse(segments[1], out _)
            && segments[2].Equals("screenshots", StringComparison.OrdinalIgnoreCase)
            && Guid.TryParse(segments[3], out _);
    }

    /// <summary>An image request gets its bare status code, not the HTML "not found" page.</summary>
    public static void DisableStatusCodePages(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.Features.Get<IStatusCodePagesFeature>() is { } feature)
        {
            feature.Enabled = false;
        }
    }
}
