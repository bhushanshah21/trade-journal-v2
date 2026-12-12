using Microsoft.Extensions.DependencyInjection;
using TradeJournal.Application.Messaging;

namespace TradeJournal.Application.Tests;

public sealed class DispatcherTests
{
    private sealed record Ping(string Text) : IRequest<string>;

    private sealed class PingHandler(List<string> log) : IRequestHandler<Ping, string>
    {
        public Task<string> Handle(Ping request, CancellationToken cancellationToken)
        {
            log.Add("handler");
            return Task.FromResult(request.Text + "!");
        }
    }

    private sealed class Outer(List<string> log) : IPipelineBehavior<Ping, string>
    {
        public async Task<string> Handle(Ping request, RequestHandlerContinuation<string> next, CancellationToken cancellationToken)
        {
            log.Add("outer");
            return await next();
        }
    }

    private sealed class Inner(List<string> log) : IPipelineBehavior<Ping, string>
    {
        public async Task<string> Handle(Ping request, RequestHandlerContinuation<string> next, CancellationToken cancellationToken)
        {
            log.Add("inner");
            return await next();
        }
    }

    [Fact]
    public async Task Runs_behaviours_in_registration_order_then_the_handler()
    {
        var log = new List<string>();
        var services = new ServiceCollection()
            .AddSingleton(log)
            .AddScoped<IDispatcher, Dispatcher>()
            .AddScoped<IRequestHandler<Ping, string>, PingHandler>()
            .AddScoped<IPipelineBehavior<Ping, string>, Outer>()
            .AddScoped<IPipelineBehavior<Ping, string>, Inner>()
            .BuildServiceProvider();

        var result = await services.GetRequiredService<IDispatcher>().Send(new Ping("hi"));

        result.Should().Be("hi!");
        log.Should().Equal("outer", "inner", "handler");
    }

    [Fact]
    public void Every_request_in_application_has_exactly_one_handler()
    {
        var requestTypes = typeof(DependencyInjection).Assembly.GetTypes()
            .Where(t => !t.IsAbstract && t.GetInterfaces().Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IRequest<>)))
            .ToList();
        var handled = DependencyInjection.FindHandlers(typeof(DependencyInjection).Assembly)
            .Select(h => h.Service.GetGenericArguments()[0])
            .ToList();

        requestTypes.Should().NotBeEmpty();
        foreach (var request in requestTypes)
        {
            handled.Count(h => h == request).Should().Be(1, $"{request.Name} needs exactly one handler");
        }
    }
}
