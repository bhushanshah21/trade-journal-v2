using System.Net;
using System.Net.Sockets;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Mvc.Testing;
using Testcontainers.PostgreSql;

namespace TradeJournal.E2E;

/// <summary>
/// Runs the browser tests against either
/// <list type="bullet">
/// <item>a running Docker Compose stack: set E2E_BASE_URL (for example http://localhost:8080), E2E_ADMIN_EMAIL and E2E_ADMIN_PASSWORD; or</item>
/// <item>by default, the app self-hosted on Kestrel against a Testcontainers PostgreSQL, with a seeded admin.</item>
/// </list>
/// Chromium is installed through Playwright on first use.
/// </summary>
public sealed class AppFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _postgres;
    private WebApplicationFactory<Program>? _factory;
    private IPlaywright? _playwright;

    public string BaseUrl { get; private set; } = string.Empty;

    public string AdminEmail { get; private set; } = string.Empty;

    public string AdminPassword { get; private set; } = string.Empty;

    public IBrowser Browser { get; private set; } = default!;

    public async Task InitializeAsync()
    {
        var external = Environment.GetEnvironmentVariable("E2E_BASE_URL");
        if (!string.IsNullOrWhiteSpace(external))
        {
            BaseUrl = external.TrimEnd('/');
            AdminEmail = Required("E2E_ADMIN_EMAIL");
            AdminPassword = Required("E2E_ADMIN_PASSWORD");
        }
        else
        {
            await StartSelfHostedAsync();
        }

        // E2E_CHROMIUM_PATH (and E2E_CHROMIUM_ARGS, space separated) run the flows on a Chromium already on the machine,
        // for environments where Playwright can't download its own; CI leaves both unset.
        var chromium = Environment.GetEnvironmentVariable("E2E_CHROMIUM_PATH");
        if (string.IsNullOrWhiteSpace(chromium))
        {
            var exitCode = Microsoft.Playwright.Program.Main(["install", "chromium"]);
            if (exitCode != 0)
            {
                throw new InvalidOperationException($"Playwright could not install Chromium (exit code {exitCode}).");
            }
        }

        _playwright = await Playwright.CreateAsync();
        var args = Environment.GetEnvironmentVariable("E2E_CHROMIUM_ARGS")?.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Browser = await _playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = true,
            ExecutablePath = string.IsNullOrWhiteSpace(chromium) ? null : chromium,
            Args = args,
        });
    }

    public async Task DisposeAsync()
    {
        if (Browser is not null)
        {
            await Browser.DisposeAsync();
        }

        _playwright?.Dispose();
        if (_factory is not null)
        {
            await _factory.DisposeAsync();
        }

        if (_postgres is not null)
        {
            await _postgres.DisposeAsync();
        }
    }

    public async Task<IPage> NewPageAsync()
    {
        var context = await Browser.NewContextAsync(new BrowserNewContextOptions { BaseURL = BaseUrl });
        context.SetDefaultTimeout(20_000);
        return await context.NewPageAsync();
    }

    private async Task StartSelfHostedAsync()
    {
        _postgres = new PostgreSqlBuilder("postgres:17-alpine").Build();
        await _postgres.StartAsync();

        AdminEmail = "admin@e2e.test";
        AdminPassword = "E2e-Adm1n-" + Guid.NewGuid().ToString("N")[..8] + "!";
        var port = FreePort();

        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("ConnectionStrings:Default", _postgres.GetConnectionString());
            builder.UseSetting("Database:MigrateOnStartup", "true");
            builder.UseSetting("Seed:AdminEmail", AdminEmail);
            builder.UseSetting("Seed:AdminPassword", AdminPassword);
            builder.UseUrls($"http://127.0.0.1:{port}");
        });
        _factory.UseKestrel();
        _factory.StartServer();
        var addresses = _factory.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()?.Addresses ?? [];
        BaseUrl = addresses.FirstOrDefault()?.Replace("[::]", "127.0.0.1", StringComparison.Ordinal).Replace("+", "127.0.0.1", StringComparison.Ordinal).TrimEnd('/')
            ?? $"http://127.0.0.1:{port}";
        Console.WriteLine($"E2E self-host addresses: {string.Join(", ", addresses)}; using {BaseUrl}");
    }

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private static string Required(string name) =>
        Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
            ? value
            : throw new InvalidOperationException($"{name} must be set when E2E_BASE_URL is set.");
}

[CollectionDefinition(Name)]
public sealed class AppCollection : ICollectionFixture<AppFixture>
{
    public const string Name = "app";
}
