namespace TradeJournal.Application.Messaging;

/// <summary>A command or query that returns <typeparamref name="TResponse"/>.</summary>
#pragma warning disable CA1040 // Marker interface carries the response type for the dispatcher.
public interface IRequest<TResponse>
{
}
#pragma warning restore CA1040

public interface IRequestHandler<in TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    Task<TResponse> Handle(TRequest request, CancellationToken cancellationToken);
}

public delegate Task<TResponse> RequestHandlerContinuation<TResponse>();

/// <summary>Runs around a handler (authorization, validation). Registered in order, outermost first.</summary>
public interface IPipelineBehavior<in TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    Task<TResponse> Handle(TRequest request, RequestHandlerContinuation<TResponse> next, CancellationToken cancellationToken);
}

public interface IDispatcher
{
    Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default);
}

/// <summary>Void response for commands.</summary>
public readonly record struct Unit
{
    public static Unit Value => default;
}
