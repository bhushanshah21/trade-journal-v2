using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;

namespace TradeJournal.Application.Messaging;

/// <summary>
/// Small hand-written dispatcher: resolves the handler and the pipeline behaviours for a request
/// from DI and runs them. Keeps Application free of third-party mediator types.
/// </summary>
public sealed class Dispatcher(IServiceProvider serviceProvider) : IDispatcher
{
    private static readonly ConcurrentDictionary<(Type Request, Type Response), object> Invokers = new();

    public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var invoker = (RequestInvoker<TResponse>)Invokers.GetOrAdd(
            (request.GetType(), typeof(TResponse)),
            static key => Activator.CreateInstance(typeof(RequestInvoker<,>).MakeGenericType(key.Request, key.Response))!);

        return invoker.Invoke(request, serviceProvider, cancellationToken);
    }

    private abstract class RequestInvoker<TResponse>
    {
        public abstract Task<TResponse> Invoke(IRequest<TResponse> request, IServiceProvider services, CancellationToken cancellationToken);
    }

    private sealed class RequestInvoker<TRequest, TResponse> : RequestInvoker<TResponse>
        where TRequest : IRequest<TResponse>
    {
        public override Task<TResponse> Invoke(IRequest<TResponse> request, IServiceProvider services, CancellationToken cancellationToken)
        {
            var typedRequest = (TRequest)request;
            var handler = services.GetRequiredService<IRequestHandler<TRequest, TResponse>>();
            var behaviors = services.GetServices<IPipelineBehavior<TRequest, TResponse>>().ToArray();

            RequestHandlerContinuation<TResponse> next = () => handler.Handle(typedRequest, cancellationToken);
            for (var i = behaviors.Length - 1; i >= 0; i--)
            {
                var behavior = behaviors[i];
                var inner = next;
                next = () => behavior.Handle(typedRequest, inner, cancellationToken);
            }

            return next();
        }
    }
}
