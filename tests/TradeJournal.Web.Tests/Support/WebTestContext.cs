using MudBlazor.Services;
using TradeJournal.Application;
using TradeJournal.Application.Abstractions;
using TradeJournal.Application.Auditing;
using TradeJournal.Application.Journal;
using TradeJournal.Application.Portfolios;
using TradeJournal.Application.Preferences;
using TradeJournal.Application.Settings;
using TradeJournal.Application.Trades;
using TradeJournal.Application.Users;
using TradeJournal.Web.Infrastructure;

namespace TradeJournal.Web.Tests.Support;

/// <summary>bUnit context with MudBlazor and the real Application pipeline over in-memory fakes.</summary>
public abstract class WebTestContext : BunitContext, IAsyncLifetime
{
    /// <summary>
    /// The default of 1 second is too short while the test classes start up in parallel: a wait can end before its condition was
    /// checked even once. A wait still returns as soon as its condition holds, so this only matters when it doesn't.
    /// </summary>
    static WebTestContext() => DefaultWaitTimeout = TimeSpan.FromSeconds(15);

    protected WebTestContext(params string[] roles)
    {
        UserId = Guid.NewGuid();
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddMudServices();
        var currentUser = new FakeCurrentUser(UserId, roles);
        Services.AddSingleton<ICurrentUser>(currentUser);
        Services.AddSingleton<IUserAccessReader>(new ClaimsUserAccess(currentUser));
        Services.AddSingleton<IAppSettingsRepository>(Settings);
        Services.AddSingleton<IUserPreferencesRepository>(Preferences);
        Services.AddSingleton<IAuditQueryService>(Audit);
        Services.AddSingleton<IUserAdminService>(new NoUsers());
        Services.AddSingleton<IPortfolioRepository>(Portfolios);
        Services.AddSingleton<ITradeRepository>(Trades);
        Labels = new InMemoryLabels(Trades);
        Services.AddSingleton<ITradeLabelRepository>(Labels);
        Services.AddSingleton<IDateTimeProvider>(Clock);
        Services.AddSingleton<IMoneyFieldCatalog>(new ReflectionMoneyFieldCatalog([typeof(WebTestContext).Assembly]));
        Services.AddScoped<BrowserTime>();
        Services.AddApplication();
    }

    protected Guid UserId { get; }

    protected InMemorySettings Settings { get; } = new();

    protected InMemoryPreferences Preferences { get; } = new();

    protected InMemoryAudit Audit { get; } = new();

    protected InMemoryPortfolios Portfolios { get; } = new();

    protected InMemoryTrades Trades { get; } = new();

    protected InMemoryLabels Labels { get; }

    protected FakeClock Clock { get; } = new();

    Task IAsyncLifetime.InitializeAsync() => Task.CompletedTask;

    // MudBlazor services are async-disposable only; xUnit v2 must dispose the context asynchronously.
    async Task IAsyncLifetime.DisposeAsync() => await DisposeAsync();
}
