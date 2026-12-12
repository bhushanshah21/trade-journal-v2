using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TradeJournal.Domain.Users;
using TradeJournal.Infrastructure.Services;

namespace TradeJournal.Infrastructure.Identity;

public enum AdminSeedResult
{
    NotConfigured,
    Created,
    AlreadyExists,
    Failed,
}

/// <summary>
/// Creates the Admin and User roles and, if Seed:AdminEmail and Seed:AdminPassword are configured,
/// the first admin. Runs as the system actor so the creation is audited. Never uses a default password.
/// </summary>
public sealed partial class AdminSeeder(
    IServiceScopeFactory scopeFactory,
    IOptions<SeedOptions> options,
    ILogger<AdminSeeder> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken) => await SeedAsync(cancellationToken).ConfigureAwait(false);

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public async Task<AdminSeedResult> SeedAsync(CancellationToken cancellationToken = default)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<CurrentUserContext>().SetSystem();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();

        foreach (var role in Roles.All)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!await roleManager.RoleExistsAsync(role).ConfigureAwait(false))
            {
                await roleManager.CreateAsync(new IdentityRole<Guid>(role)).ConfigureAwait(false);
            }
        }

        var email = options.Value.AdminEmail?.Trim();
        var password = options.Value.AdminPassword;
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrEmpty(password))
        {
            LogNotConfigured(logger);
            return AdminSeedResult.NotConfigured;
        }

        var existing = await userManager.FindByEmailAsync(email).ConfigureAwait(false);
        if (existing is not null)
        {
            if (!await userManager.IsInRoleAsync(existing, Roles.Admin).ConfigureAwait(false))
            {
                await userManager.AddToRoleAsync(existing, Roles.Admin).ConfigureAwait(false);
            }

            return AdminSeedResult.AlreadyExists;
        }

        var admin = new AppUser { UserName = email, Email = email, EmailConfirmed = true };
        var created = await userManager.CreateAsync(admin, password).ConfigureAwait(false);
        if (!created.Succeeded)
        {
            LogCreateFailed(logger, string.Join(" ", created.Errors.Select(e => e.Code)));
            return AdminSeedResult.Failed;
        }

        await userManager.AddToRolesAsync(admin, [Roles.Admin, Roles.User]).ConfigureAwait(false);
        LogCreated(logger, email);
        return AdminSeedResult.Created;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Seed:AdminEmail or Seed:AdminPassword is not configured; no admin user was seeded.")]
    private static partial void LogNotConfigured(ILogger logger);

    [LoggerMessage(Level = LogLevel.Error, Message = "Seeding the admin user failed: {Errors}")]
    private static partial void LogCreateFailed(ILogger logger, string errors);

    [LoggerMessage(Level = LogLevel.Information, Message = "Seeded admin user {Email}.")]
    private static partial void LogCreated(ILogger logger, string email);
}
