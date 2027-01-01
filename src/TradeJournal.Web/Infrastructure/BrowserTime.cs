using Microsoft.JSInterop;

namespace TradeJournal.Web.Infrastructure;

/// <summary>Times are stored in UTC and shown in the browser's time zone (falls back to UTC).</summary>
public sealed class BrowserTime(IJSRuntime js)
{
    private TimeZoneInfo? _zone;

    public TimeZoneInfo Zone => _zone ?? TimeZoneInfo.Utc;

    public async Task InitializeAsync()
    {
        if (_zone is not null)
        {
            return;
        }

        try
        {
            var id = await js.InvokeAsync<string?>("tradeJournal.timeZone");
            _zone = !string.IsNullOrEmpty(id) && TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone) ? zone : TimeZoneInfo.Utc;
        }
        catch (Exception ex) when (ex is JSException or InvalidOperationException or TaskCanceledException)
        {
            _zone = TimeZoneInfo.Utc;
        }
    }

    public DateTimeOffset ToLocal(DateTimeOffset utc) => TimeZoneInfo.ConvertTime(utc, Zone);

    /// <summary>A date and time without seconds, for example "2026-12-02 14:27".</summary>
    public string Format(DateTimeOffset utc) =>
        ToLocal(utc).ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>A date and time with seconds, for the audit trail where the order of events within a minute matters.</summary>
    public string FormatWithSeconds(DateTimeOffset utc) =>
        ToLocal(utc).ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The local date alone, for example "2026-12-02".</summary>
    public string FormatDate(DateTimeOffset utc) =>
        ToLocal(utc).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Start of the given local calendar day, in UTC.</summary>
    public DateTimeOffset StartOfLocalDayUtc(DateTime localDate) => ToUtc(localDate.Date);

    /// <summary>Last tick of the given local calendar day, in UTC.</summary>
    public DateTimeOffset EndOfLocalDayUtc(DateTime localDate) => ToUtc(localDate.Date.AddDays(1).AddTicks(-1));

    /// <summary>A date and time typed in the browser's time zone, in UTC.</summary>
    public DateTimeOffset LocalToUtc(DateTime local) => ToUtc(local);

    private DateTimeOffset ToUtc(DateTime local)
    {
        var unspecified = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        return new DateTimeOffset(unspecified, Zone.GetUtcOffset(unspecified)).ToUniversalTime();
    }
}
