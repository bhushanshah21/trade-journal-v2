using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TradeJournal.Application.Abstractions;
using TradeJournal.Application.Journal;
using TradeJournal.Application.Portfolios;
using TradeJournal.Application.Preferences;
using TradeJournal.Application.Settings;
using TradeJournal.Application.Trades;
using TradeJournal.Application.Users;
using TradeJournal.Domain.Users;

namespace TradeJournal.Web.Tests.Support;

/// <summary>
/// The real web app over in-memory repositories, with no database and no hosted services. A request with
/// <see cref="HeaderAuthHandler.Header"/> is signed in as that user id; any other request goes through the app's own
/// cookie scheme, so anonymous handling is the app's.
/// </summary>
public sealed class EndpointFactory : WebApplicationFactory<Program>
{
    public InMemoryTrades Trades { get; } = new();

    public InMemoryPreferences Preferences { get; } = new();

    public HttpClient ClientFor(Guid? userId)
    {
        var client = CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        if (userId is { } id)
        {
            client.DefaultRequestHeaders.Add(HeaderAuthHandler.Header, id.ToString());
        }

        return client;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Default", "Host=localhost;Database=unused;Username=unused;Password=unused");
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IHostedService>();
            services.AddSingleton<ITradeRepository>(Trades);
            services.AddSingleton<ITradeLabelRepository>(new InMemoryLabels(Trades));
            services.AddSingleton<IPortfolioRepository>(new InMemoryPortfolios());
            services.AddSingleton<IUserPreferencesRepository>(Preferences);
            services.AddSingleton<IAppSettingsRepository>(new InMemorySettings());
            services.AddScoped<IUserAccessReader, ClaimsUserAccess>();
            services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, HeaderAuthHandler>(HeaderAuthHandler.SchemeName, null);
            services.PostConfigure<CookieAuthenticationOptions>(IdentityConstants.ApplicationScheme, options =>
                options.ForwardDefaultSelector = context => context.Request.Headers.ContainsKey(HeaderAuthHandler.Header) ? HeaderAuthHandler.SchemeName : null);
        });
    }
}

/// <summary>Signs a test request in as the user id in its header, in the User role.</summary>
public sealed class HeaderAuthHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "TestHeader";

    public const string Header = "X-Test-User";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Guid.TryParse(Request.Headers[Header].ToString(), out var userId))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var identity = new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, userId.ToString()), new Claim(ClaimTypes.Email, $"{userId}@example.com"), new Claim(ClaimTypes.Role, Roles.User)],
            SchemeName);
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName)));
    }
}
