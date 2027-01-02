using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server.Circuits;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using MudBlazor.Services;
using TradeJournal.Application;
using TradeJournal.Infrastructure;
using TradeJournal.Web.Components;
using TradeJournal.Web.Components.Account;
using TradeJournal.Web.Infrastructure;

namespace TradeJournal.Web;

public static class WebAppBuilder
{
    public const string MigrateSwitch = "--migrate";

    /// <summary>Composition root. <c>--migrate</c> applies migrations at startup outside Development.</summary>
    public static WebApplication Build(string[] args, Action<WebApplicationBuilder>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(args);
        var migrate = args.Contains(MigrateSwitch, StringComparer.Ordinal);
        var builder = WebApplication.CreateBuilder(args.Where(a => a != MigrateSwitch).ToArray());

        if (migrate || builder.Environment.IsDevelopment())
        {
            builder.Configuration.AddInMemoryCollection([new("Database:MigrateOnStartup", "true")]);
        }

        configure?.Invoke(builder);
        ConfigureServices(builder.Services, builder.Configuration);

        var app = builder.Build();
        ConfigurePipeline(app);
        return app;
    }

    private static void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddRazorComponents().AddInteractiveServerComponents();
        services.AddMudServices(config =>
        {
            // Bottom right, so a message never covers Sign out in the app bar.
            config.SnackbarConfiguration.PositionClass = MudBlazor.Defaults.Classes.Position.BottomRight;
        });

        services.AddCascadingAuthenticationState();
        services.AddScoped<AuthenticationStateProvider, IdentityRevalidatingAuthenticationStateProvider>();
        services.AddScoped<CircuitHandler, UserCircuitHandler>();
        services.AddScoped<BrowserTime>();
        services.AddScoped<UiPreferences>();
        services.AddScoped<ShellState>();

        services.AddAuthentication(options =>
            {
                options.DefaultScheme = IdentityConstants.ApplicationScheme;
                options.DefaultSignInScheme = IdentityConstants.ExternalScheme;
            })
            .AddIdentityCookies();
        services.ConfigureApplicationCookie(options =>
        {
            options.LoginPath = "/account/login";
            options.LogoutPath = "/account/logout";
            options.AccessDeniedPath = "/forbidden";
            options.Cookie.Name = "tradejournal.auth";
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Lax;

            // An image request can't follow a login redirect, so a screenshot address answers 401 instead.
            var redirectToLogin = options.Events.OnRedirectToLogin;
            options.Events.OnRedirectToLogin = context =>
            {
                if (ScreenshotEndpoints.IsScreenshotPath(context.Request.Path))
                {
                    ScreenshotEndpoints.DisableStatusCodePages(context.HttpContext);
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    return Task.CompletedTask;
                }

                return redirectToLogin(context);
            };
        });

        // Check the cookie against the database on every request: a changed security stamp (lock, password
        // change) signs the user out at once, and roles are re-read, so a demoted admin gets 403 on the next
        // page load instead of up to 30 minutes later (the default interval).
        services.Configure<SecurityStampValidatorOptions>(options => options.ValidationInterval = TimeSpan.Zero);

        // Everything requires a signed-in user unless marked [AllowAnonymous] (login, register, errors, static files).
        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

        var keysPath = configuration["DataProtection:KeysPath"];
        if (!string.IsNullOrWhiteSpace(keysPath))
        {
            services.AddDataProtection()
                .SetApplicationName("TradeJournal")
                .PersistKeysToFileSystem(new DirectoryInfo(keysPath));
        }

        services.AddApplication();
        services.AddInfrastructure(configuration);
    }

    private static void ConfigurePipeline(WebApplication app)
    {
        if (!app.Environment.IsDevelopment())
        {
            app.UseExceptionHandler("/error", createScopeForErrors: true);
        }

        app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);

        app.UseAuthentication();
        app.UseMiddleware<CurrentUserMiddleware>();
        app.UseAuthorization();
        app.UseAntiforgery();

        app.MapStaticAssets().AllowAnonymous();
        app.MapRazorComponents<App>().AddInteractiveServerRenderMode();
        app.MapAccountEndpoints();
        app.MapScreenshotEndpoints();
    }
}
