using System.Reflection;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TradeJournal.Application.Auditing;
using TradeJournal.Application.Authorization;
using TradeJournal.Application.Messaging;
using TradeJournal.Application.Portfolios;
using TradeJournal.Application.Trades;
using TradeJournal.Application.Validation;
using TradeJournal.Domain.Auditing;

namespace TradeJournal.Application;

public static class DependencyInjection
{
    /// <summary>Registers the dispatcher, the pipeline (authorization, then validation), handlers and validators.</summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        var assembly = typeof(DependencyInjection).Assembly;

        services.AddScoped<IDispatcher, Dispatcher>();

        // Order matters: authorization runs before validation so unauthorized callers learn nothing.
        services.AddScoped(typeof(IPipelineBehavior<,>), typeof(AuthorizationBehavior<,>));
        services.AddScoped(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));

        foreach (var (service, implementation) in FindHandlers(assembly))
        {
            services.AddScoped(service, implementation);
        }

        services.AddValidatorsFromAssembly(assembly, ServiceLifetime.Singleton, includeInternalTypes: true);

        services.TryAddSingleton<IMoneyFieldCatalog>(_ => new ReflectionMoneyFieldCatalog([typeof(IAuditable).Assembly]));
        services.AddScoped<AuditRedactor>();
        services.AddScoped<PortfolioMapper>();
        services.AddScoped<TradeMapper>();

        return services;
    }

    internal static IEnumerable<(Type Service, Type Implementation)> FindHandlers(Assembly assembly) =>
        from type in assembly.GetTypes()
        where type is { IsClass: true, IsAbstract: false, IsGenericTypeDefinition: false }
        from iface in type.GetInterfaces()
        where iface.IsGenericType && iface.GetGenericTypeDefinition() == typeof(IRequestHandler<,>)
        select (iface, type);
}
