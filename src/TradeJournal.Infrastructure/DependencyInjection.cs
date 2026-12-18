using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TradeJournal.Application.Abstractions;
using TradeJournal.Application.Auditing;
using TradeJournal.Application.Journal;
using TradeJournal.Application.Portfolios;
using TradeJournal.Application.Preferences;
using TradeJournal.Application.Settings;
using TradeJournal.Application.Trades;
using TradeJournal.Application.Users;
using TradeJournal.Infrastructure.Auditing;
using TradeJournal.Infrastructure.Identity;
using TradeJournal.Infrastructure.Persistence;
using TradeJournal.Infrastructure.Services;

namespace TradeJournal.Infrastructure;

public static class DependencyInjection
{
    public const string ConnectionStringName = "Default";

    /// <summary>
    /// Registers persistence (a scoped <see cref="IDbContextFactory{TContext}"/> so every operation gets a
    /// short-lived context with the scope's audit interceptor), Identity with roles and the auditing
    /// sign-in manager, repositories, and the startup migrator and admin seeder.
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var connectionString = configuration.GetConnectionString(ConnectionStringName);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                $"Connection string '{ConnectionStringName}' is not configured. Set ConnectionStrings:{ConnectionStringName} with user-secrets or the ConnectionStrings__{ConnectionStringName} environment variable.");
        }

        return services.AddInfrastructure(connectionString, configuration);
    }

    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string connectionString, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IDateTimeProvider, SystemDateTimeProvider>();
        services.TryAddScoped<CurrentUserContext>();
        services.TryAddScoped<ICurrentUser>(sp => sp.GetRequiredService<CurrentUserContext>());

        services.AddScoped<AuditSaveChangesInterceptor>();
        services.AddDbContextFactory<AppDbContext>(
            (sp, options) =>
            {
                ConfigureDbContext(options, connectionString);
                options.AddInterceptors(sp.GetRequiredService<AuditSaveChangesInterceptor>());
            },
            ServiceLifetime.Scoped);
        services.TryAddScoped(sp => sp.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContext());

        services.AddIdentityCore<AppUser>(options =>
            {
                options.User.RequireUniqueEmail = true;
                options.SignIn.RequireConfirmedAccount = false;
                options.Password.RequiredLength = 8;
                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
            })
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<AppDbContext>()
            .AddSignInManager<AuditingSignInManager>()
            .AddDefaultTokenProviders();
        services.AddHttpContextAccessor();

        services.AddScoped<IAuthEventAuditor, AuthEventAuditor>();
        services.AddScoped<IAppSettingsRepository, AppSettingsRepository>();
        services.AddScoped<IUserPreferencesRepository, UserPreferencesRepository>();
        services.AddScoped<IPortfolioRepository, PortfolioRepository>();
        services.AddScoped<ITradeRepository, TradeRepository>();
        services.AddScoped<ITradeLabelRepository, TradeLabelRepository>();
        services.AddScoped<IAuditQueryService, AuditQueryService>();
        services.AddScoped<IUserAdminService, UserAdminService>();
        services.AddScoped<IUserAccessReader, UserAccessReader>();
        services.AddScoped<SessionValidator>();
        services.AddScoped<AccountService>();

        services.Configure<SeedOptions>(configuration.GetSection(SeedOptions.SectionName));
        services.Configure<DatabaseOptions>(configuration.GetSection(DatabaseOptions.SectionName));

        // Hosted services start in registration order: migrate first, then seed.
        services.AddHostedService<DatabaseMigrator>();
        services.AddSingleton<AdminSeeder>();
        services.AddHostedService(sp => sp.GetRequiredService<AdminSeeder>());

        return services;
    }

    internal static void ConfigureDbContext(DbContextOptionsBuilder options, string connectionString) =>
        options
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history"))
            .UseSnakeCaseNamingConvention();
}
