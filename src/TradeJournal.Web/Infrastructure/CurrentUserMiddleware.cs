using TradeJournal.Infrastructure.Services;

namespace TradeJournal.Web.Infrastructure;

/// <summary>Fills the request's <see cref="CurrentUserContext"/> (user, IP, correlation id) after authentication.</summary>
public sealed class CurrentUserMiddleware(RequestDelegate next)
{
    public const string CorrelationHeader = "X-Correlation-Id";

    public Task InvokeAsync(HttpContext context, CurrentUserContext currentUser)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(currentUser);

        var incoming = context.Request.Headers[CorrelationHeader].ToString();
        var correlationId = IsSafe(incoming) ? incoming : CurrentUserContext.NewCorrelationId();
        currentUser.Set(context.User, context.Connection.RemoteIpAddress?.ToString(), correlationId);
        context.Response.Headers[CorrelationHeader] = correlationId;

        return next(context);
    }

    private static bool IsSafe(string value) =>
        value.Length is > 0 and <= 64 && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.');
}
