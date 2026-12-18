using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using TradeJournal.Application.Journal;
using TradeJournal.Web.Infrastructure;

namespace TradeJournal.Web.Components.Pages.Journal;

/// <summary>
/// A page whose filter lives in its URL: the trades grid, the journal and the stats page. The filter is read from the URL
/// when the page opens and again when the URL changes (back and forward), and every change made in the filter bar is
/// written back to the URL.
/// </summary>
public abstract class JournalFilterPage : ComponentBase, IDisposable
{
    [Inject]
    protected NavigationManager Navigation { get; set; } = default!;

    [Inject]
    protected BrowserTime Time { get; set; } = default!;

    protected JournalFilterModel Filter { get; private set; } = JournalFilterModel.Empty;

    /// <summary>The page's own path, for example <c>/journal</c>.</summary>
    protected abstract string BasePath { get; }

    /// <summary>Which date the range matches when the URL doesn't say.</summary>
    protected abstract JournalDateBasis DefaultDateBasis { get; }

    /// <summary>The filter as the Application layer takes it.</summary>
    protected JournalFilter CurrentFilter(JournalSort sort = JournalSort.OpenedDesc) => Filter.ToFilter(Time, DefaultDateBasis, sort);

    protected override void OnInitialized()
    {
        Filter = JournalFilterQueryString.Parse(Navigation.Uri);
        Navigation.LocationChanged += OnLocationChanged;
    }

    /// <summary>Applies a filter from the filter bar: the URL changes in place (no new history entry) and the page reloads its data.</summary>
    protected async Task SetFilterAsync(JournalFilterModel value)
    {
        ArgumentNullException.ThrowIfNull(value);
        Filter = value;
        Navigation.NavigateTo(JournalFilterQueryString.Uri(BasePath, value), replace: true);
        await OnFilterChangedAsync();
    }

    /// <summary>Reloads the page's data for <see cref="Filter"/>.</summary>
    protected abstract Task OnFilterChangedAsync();

    private void OnLocationChanged(object? sender, LocationChangedEventArgs e)
    {
        var path = Navigation.ToBaseRelativePath(e.Location).Split('?', '#')[0].TrimEnd('/');
        if (!string.Equals("/" + path, BasePath, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var parsed = JournalFilterQueryString.Parse(e.Location);
        if (parsed.SameAs(Filter))
        {
            return;
        }

        _ = InvokeAsync(async () =>
        {
            Filter = parsed;
            await OnFilterChangedAsync();
            StateHasChanged();
        });
    }

    public void Dispose()
    {
        Navigation.LocationChanged -= OnLocationChanged;
        GC.SuppressFinalize(this);
    }
}
