using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using TradeJournal.Application;
using TradeJournal.Domain.Auditing;
using TradeJournal.Domain.Users;
using TradeJournal.Infrastructure.Identity;
using TradeJournal.Infrastructure.Persistence;
using TradeJournal.Infrastructure.Services;

namespace TradeJournal.Infrastructure.Tests.Support;

/// <summary>The real Application + Infrastructure service graph against a test database.</summary>
public sealed class TestHost : IAsyncDisposable
{
    private TestHost(ServiceProvider services, string connectionString, ListLoggerProvider logs)
    {
        Services = services;
        ConnectionString = connectionString;
        Logs = logs;
    }

    public ServiceProvider Services { get; }

    public string ConnectionString { get; }

    public ListLoggerProvider Logs { get; }

    public static async Task<TestHost> CreateAsync(
        PostgresFixture fixture,
        IDictionary<string, string?>? settings = null,
        Action<IServiceCollection>? configure = null,
        string? connectionString = null)
    {
        connectionString ??= await fixture.CreateMigratedDatabaseAsync();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings ?? new Dictionary<string, string?>()).Build();
        var logs = new ListLoggerProvider();

        var services = new ServiceCollection();
        services.AddLogging(b => b.AddProvider(logs));
        services.AddSingleton<IConfiguration>(configuration);
        configure?.Invoke(services);
        services.AddApplication();
        services.AddInfrastructure(connectionString, configuration);
        services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();

        var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        var host = new TestHost(provider, connectionString, logs);
        await host.Services.GetRequiredService<AdminSeeder>().SeedAsync(); // roles
        return host;
    }

    /// <summary>A DI scope acting as <paramref name="principal"/> (anonymous when null), with an HttpContext.</summary>
    public AsyncServiceScope Scope(ClaimsPrincipal? principal = null, string? ip = "10.0.0.1", string? correlationId = null)
    {
        var scope = Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<CurrentUserContext>().Set(principal, ip, correlationId ?? "corr-" + Guid.NewGuid().ToString("N")[..8]);
        var accessor = scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>();
        accessor.HttpContext = new DefaultHttpContext
        {
            RequestServices = scope.ServiceProvider,
            User = principal ?? new ClaimsPrincipal(new ClaimsIdentity()),
        };
        return scope;
    }

    public static ClaimsPrincipal Principal(Guid userId, string userName, params string[] roles)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, userId.ToString()),
            new(ClaimTypes.Name, userName),
        };
        claims.AddRange(roles.Select(r => new Claim(ClaimTypes.Role, r)));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "Test"));
    }

    /// <summary>Creates a user with the given roles (as the system actor) and returns it.</summary>
    public async Task<AppUser> CreateUserAsync(string email, string password = "Passw0rd!x", params string[] roles)
    {
        await using var scope = Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<CurrentUserContext>().SetSystem();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var user = new AppUser { UserName = email, Email = email };
        var result = await users.CreateAsync(user, password);
        result.Succeeded.Should().BeTrue(string.Join(", ", result.Errors.Select(e => e.Description)));
        if (roles.Length > 0)
        {
            (await users.AddToRolesAsync(user, roles)).Succeeded.Should().BeTrue();
        }

        return user;
    }

    public Task<AppUser> CreateAdminAsync(string email) => CreateUserAsync(email, "Passw0rd!x", Roles.Admin, Roles.User);

    /// <summary>A plain context with no interceptor, for reading and tampering in tests.</summary>
    public AppDbContext RawContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>();
        DependencyInjection.ConfigureDbContext(options, ConnectionString);
        return new AppDbContext(options.Options);
    }

    public async Task<List<AuditEntry>> AuditRowsAsync(Func<IQueryable<AuditEntry>, IQueryable<AuditEntry>>? filter = null)
    {
        await using var context = RawContext();
        var query = context.AuditEntries.AsNoTracking();
        if (filter is not null)
        {
            query = filter(query);
        }

        return await query.OrderBy(e => e.Id).ToListAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await Services.DisposeAsync();

        // Every test has its own database, so its idle pooled connections would otherwise pile up until the server's
        // connection limit is reached. Tests in the collection run one at a time, so clearing every pool is safe.
        NpgsqlConnection.ClearAllPools();
    }
}

public sealed class ListLoggerProvider : ILoggerProvider
{
    private readonly List<(LogLevel Level, string Category, string Message)> _entries = [];

    public IReadOnlyList<(LogLevel Level, string Category, string Message)> Entries
    {
        get
        {
            lock (_entries)
            {
                return _entries.ToList();
            }
        }
    }

    public ILogger CreateLogger(string categoryName) => new ListLogger(this, categoryName);

    public void Dispose()
    {
    }

    private sealed class ListLogger(ListLoggerProvider owner, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (owner._entries)
            {
                owner._entries.Add((logLevel, category, formatter(state, exception)));
            }
        }
    }
}
