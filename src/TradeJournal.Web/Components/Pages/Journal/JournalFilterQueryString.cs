using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Primitives;
using TradeJournal.Application.Journal;
using TradeJournal.Domain.Journal;
using TradeJournal.Domain.Trades;

namespace TradeJournal.Web.Components.Pages.Journal;

/// <summary>
/// Reads and writes <see cref="JournalFilterModel"/> in a page URL, so a filtered view can be bookmarked, survives a reload
/// and moves with the user between the trades grid, the journal and the stats page. Values that don't parse are ignored,
/// so a hand-edited URL never breaks the page.
/// </summary>
public static class JournalFilterQueryString
{
    public const string Portfolio = "portfolio";
    public const string Instrument = "instrument";
    public const string Status = "status";
    public const string Symbol = "symbol";
    public const string Direction = "direction";
    public const string Style = "style";
    public const string Setup = "setup";
    public const string Tag = "tag";
    public const string Mistake = "mistake";
    public const string Outcome = "outcome";
    public const string Stop = "stop";
    public const string Rating = "rating";
    public const string Dates = "dates";
    public const string From = "from";
    public const string To = "to";
    public const string Deleted = "deleted";

    private const int MaxText = 100;
    private const string DateFormat = "yyyy-MM-dd";

    /// <summary>The filter in a URL (absolute or relative) or a query string; a URL without one is the empty filter.</summary>
    public static JournalFilterModel Parse(string? uriOrQuery)
    {
        var query = QueryHelpers.ParseQuery(QueryPart(uriOrQuery));
        return new JournalFilterModel
        {
            PortfolioId = First(query, Portfolio) is { } p && Guid.TryParse(p, out var portfolio) ? portfolio : null,
            Instrument = EnumValue<InstrumentType>(query, Instrument),
            Status = EnumValue<TradeStatus>(query, Status),
            Symbol = Text(query, Symbol),
            Direction = EnumValue<TradeDirection>(query, Direction),
            Style = EnumValue<TradeStyle>(query, Style),
            Setup = Text(query, Setup),
            TagIds = Ids(query, Tag),
            MistakeIds = Ids(query, Mistake),
            Outcome = EnumValue<TradeOutcome>(query, Outcome),
            HasStop = First(query, Stop) switch
            {
                "with" => true,
                "without" => false,
                _ => null,
            },
            Rating = First(query, Rating) is { } r && int.TryParse(r, NumberStyles.None, CultureInfo.InvariantCulture, out var rating) && rating is >= 1 and <= 5 ? rating : null,
            DateBasis = EnumValue<JournalDateBasis>(query, Dates),
            From = Date(query, From),
            To = Date(query, To),
            IncludeDeleted = First(query, Deleted) is "1" or "true",
        };
    }

    /// <summary>The query string for the filter, without the leading "?"; empty for the empty filter.</summary>
    public static string Write(JournalFilterModel filter)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var parts = new List<(string Key, string Value)>();
        void Add(string key, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                parts.Add((key, value));
            }
        }

        Add(Portfolio, filter.PortfolioId?.ToString());
        Add(Instrument, Name(filter.Instrument));
        Add(Status, Name(filter.Status));
        Add(Symbol, filter.Symbol?.Trim());
        Add(Direction, Name(filter.Direction));
        Add(Style, Name(filter.Style));
        Add(Setup, filter.Setup?.Trim());
        foreach (var id in filter.TagIds.Distinct())
        {
            Add(Tag, id.ToString());
        }

        foreach (var id in filter.MistakeIds.Distinct())
        {
            Add(Mistake, id.ToString());
        }

        Add(Outcome, Name(filter.Outcome));
        Add(Stop, filter.HasStop switch
        {
            true => "with",
            false => "without",
            null => null,
        });
        Add(Rating, filter.Rating?.ToString(CultureInfo.InvariantCulture));
        Add(Dates, Name(filter.DateBasis));
        Add(From, filter.From?.ToString(DateFormat, CultureInfo.InvariantCulture));
        Add(To, filter.To?.ToString(DateFormat, CultureInfo.InvariantCulture));
        Add(Deleted, filter.IncludeDeleted ? "1" : null);

        var builder = new StringBuilder();
        foreach (var (key, value) in parts)
        {
            builder.Append(builder.Length == 0 ? string.Empty : "&").Append(key).Append('=').Append(System.Uri.EscapeDataString(value));
        }

        return builder.ToString();
    }

    /// <summary>A page path with the filter's query string, for example <c>/journal?tag=…</c>.</summary>
    public static string Uri(string path, JournalFilterModel filter)
    {
        var query = Write(filter);
        return query.Length == 0 ? path : $"{path}?{query}";
    }

    private static string QueryPart(string? uriOrQuery)
    {
        if (string.IsNullOrEmpty(uriOrQuery))
        {
            return string.Empty;
        }

        var start = uriOrQuery.IndexOf('?', StringComparison.Ordinal);
        var query = start >= 0 ? uriOrQuery[start..] : uriOrQuery.Contains('=', StringComparison.Ordinal) ? "?" + uriOrQuery : string.Empty;
        var hash = query.IndexOf('#', StringComparison.Ordinal);
        return hash >= 0 ? query[..hash] : query;
    }

    private static string? First(Dictionary<string, StringValues> query, string key) =>
        query.TryGetValue(key, out var values) && values.Count > 0 ? values[0] : null;

    private static string? Text(Dictionary<string, StringValues> query, string key)
    {
        var value = First(query, key)?.Trim();
        return string.IsNullOrEmpty(value) ? null : value.Length > MaxText ? value[..MaxText] : value;
    }

    private static List<Guid> Ids(Dictionary<string, StringValues> query, string key) =>
        query.TryGetValue(key, out var values)
            ? values.Select(v => Guid.TryParse(v, out var id) ? id : Guid.Empty).Where(id => id != Guid.Empty).Distinct().Take(JournalFilter.MaxLabelIds).ToList()
            : [];

    private static DateOnly? Date(Dictionary<string, StringValues> query, string key) =>
        First(query, key) is { } value && DateOnly.TryParseExact(value, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

    private static T? EnumValue<T>(Dictionary<string, StringValues> query, string key)
        where T : struct, Enum =>
        First(query, key) is { } value && !value.Any(char.IsDigit) && Enum.TryParse<T>(value, ignoreCase: true, out var parsed) && Enum.IsDefined(parsed) ? parsed : null;

    private static string? Name<T>(T? value)
        where T : struct, Enum =>
        value?.ToString().ToLowerInvariant();
}
