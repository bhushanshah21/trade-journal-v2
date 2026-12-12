using TradeJournal.Application.Abstractions;
using TradeJournal.Application.Exceptions;
using TradeJournal.Application.Messaging;
using TradeJournal.Domain.Portfolios;

namespace TradeJournal.Application.Portfolios;

/// <summary>The signed-in user's own portfolios, ordered by name. Deleted ones only when asked for.</summary>
public sealed record ListMyPortfoliosQuery(bool IncludeDeleted = false) : IRequest<IReadOnlyList<PortfolioDto>>;

public sealed class ListMyPortfoliosHandler(ICurrentUser currentUser, IPortfolioRepository portfolios, PortfolioMapper mapper)
    : IRequestHandler<ListMyPortfoliosQuery, IReadOnlyList<PortfolioDto>>
{
    public async Task<IReadOnlyList<PortfolioDto>> Handle(ListMyPortfoliosQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var owner = currentUser.RequireUserId();
        var items = await portfolios.ListForOwnerAsync(owner, request.IncludeDeleted, cancellationToken).ConfigureAwait(false);
        return await mapper.ToDtosAsync(items, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>One of the signed-in user's active portfolios. Missing, deleted and other users' portfolios are all "not found".</summary>
public sealed record GetMyPortfolioQuery(Guid Id) : IRequest<PortfolioDto>;

public sealed class GetMyPortfolioHandler(ICurrentUser currentUser, IPortfolioRepository portfolios, PortfolioMapper mapper)
    : IRequestHandler<GetMyPortfolioQuery, PortfolioDto>
{
    public async Task<PortfolioDto> Handle(GetMyPortfolioQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var owner = currentUser.RequireUserId();
        var portfolio = await portfolios.GetForOwnerAsync(request.Id, owner, includeDeleted: false, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException(PortfolioMessages.NotFound);
        return await mapper.ToDtoAsync(portfolio, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>The currency codes a portfolio can use, for the dropdown.</summary>
public sealed record ListSupportedCurrenciesQuery : IRequest<IReadOnlyList<string>>;

public sealed class ListSupportedCurrenciesHandler : IRequestHandler<ListSupportedCurrenciesQuery, IReadOnlyList<string>>
{
    private static readonly IReadOnlyList<string> Codes = Currency.Supported.Select(c => c.Code).ToList();

    public Task<IReadOnlyList<string>> Handle(ListSupportedCurrenciesQuery request, CancellationToken cancellationToken) =>
        Task.FromResult(Codes);
}

internal static class CurrentUserExtensions
{
    /// <summary>
    /// The owner id for every portfolio request. It always comes from the signed-in user, never from the request.
    /// </summary>
    public static Guid RequireUserId(this ICurrentUser currentUser) =>
        currentUser.UserId ?? throw new ForbiddenException("You must be signed in.");
}
