using FluentValidation;
using TradeJournal.Application.Abstractions;
using TradeJournal.Application.Exceptions;
using TradeJournal.Application.Messaging;
using TradeJournal.Application.Trades;
using TradeJournal.Domain.Common;
using TradeJournal.Domain.Portfolios;

namespace TradeJournal.Application.Portfolios;

/// <summary>Creates a portfolio for the signed-in user. Returns its id.</summary>
public sealed record CreatePortfolioCommand(string Name, string CurrencyCode, decimal StartingBalance) : IRequest<Guid>;

public sealed class CreatePortfolioValidator : AbstractValidator<CreatePortfolioCommand>
{
    public CreatePortfolioValidator()
    {
        PortfolioRules.Name(RuleFor(c => c.Name));
        PortfolioRules.CurrencyCode(RuleFor(c => c.CurrencyCode));
        RuleFor(c => c.StartingBalance).Custom((balance, context) =>
        {
            if (PortfolioRules.BalanceError(balance, context.InstanceToValidate.CurrencyCode) is { } error)
            {
                context.AddFailure(nameof(CreatePortfolioCommand.StartingBalance), error);
            }
        });
    }
}

public sealed class CreatePortfolioHandler(ICurrentUser currentUser, IPortfolioRepository portfolios, IDateTimeProvider clock)
    : IRequestHandler<CreatePortfolioCommand, Guid>
{
    public async Task<Guid> Handle(CreatePortfolioCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var owner = currentUser.RequireUserId();
        var portfolio = PortfolioRules.Domain(() =>
            new Portfolio(owner, PortfolioName.Create(request.Name), Currency.FromCode(request.CurrencyCode), request.StartingBalance, clock.UtcNow));

        if (await portfolios.FindActiveNameAsync(owner, portfolio.Name, exceptId: null, cancellationToken).ConfigureAwait(false) is { } existing)
        {
            throw new BusinessRuleException(PortfolioMessages.DuplicateName(existing));
        }

        portfolios.Add(portfolio);
        await portfolios.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return portfolio.Id;
    }
}

/// <summary>
/// Edits one of the signed-in user's portfolios. A null <see cref="StartingBalance"/> keeps the stored one (the edit
/// dialog sends null while dollar amounts are hidden). <see cref="Version"/> is the version the user loaded.
/// </summary>
public sealed record UpdatePortfolioCommand(Guid Id, string Name, string CurrencyCode, decimal? StartingBalance, uint Version) : IRequest<Unit>;

public sealed class UpdatePortfolioValidator : AbstractValidator<UpdatePortfolioCommand>
{
    public UpdatePortfolioValidator()
    {
        RuleFor(c => c.Id).NotEmpty();
        PortfolioRules.Name(RuleFor(c => c.Name));
        PortfolioRules.CurrencyCode(RuleFor(c => c.CurrencyCode));
        RuleFor(c => c.StartingBalance).Custom((balance, context) =>
        {
            if (balance is { } value && PortfolioRules.BalanceError(value, context.InstanceToValidate.CurrencyCode) is { } error)
            {
                context.AddFailure(nameof(UpdatePortfolioCommand.StartingBalance), error);
            }
        });
    }
}

public sealed class UpdatePortfolioHandler(ICurrentUser currentUser, IPortfolioRepository portfolios, ITradeRepository trades, IDateTimeProvider clock)
    : IRequestHandler<UpdatePortfolioCommand, Unit>
{
    public async Task<Unit> Handle(UpdatePortfolioCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var owner = currentUser.RequireUserId();
        var portfolio = await portfolios.GetForUpdateAsync(request.Id, owner, includeDeleted: false, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException(PortfolioMessages.NotFound);
        PortfolioRules.EnsureVersion(portfolio, request.Version);

        var name = PortfolioRules.Domain(() => PortfolioName.Create(request.Name));
        var currency = PortfolioRules.Domain(() => Currency.FromCode(request.CurrencyCode));
        if (await portfolios.FindActiveNameAsync(owner, name.Value, portfolio.Id, cancellationToken).ConfigureAwait(false) is { } existing)
        {
            throw new BusinessRuleException(PortfolioMessages.DuplicateName(existing));
        }

        if (!string.Equals(portfolio.CurrencyCode, currency.Code, StringComparison.Ordinal)
            && await trades.PortfolioHasTradesAsync(portfolio.Id, includeDeleted: true, cancellationToken).ConfigureAwait(false))
        {
            throw new BusinessRuleException(TradeMessages.CurrencyLocked);
        }

        var changed = PortfolioRules.Domain(() => portfolio.Edit(name, currency, request.StartingBalance, clock.UtcNow));
        if (changed)
        {
            await portfolios.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return Unit.Value;
    }
}

/// <summary>Soft-deletes one of the signed-in user's portfolios. It can be restored later.</summary>
public sealed record DeletePortfolioCommand(Guid Id, uint Version) : IRequest<Unit>;

public sealed class DeletePortfolioHandler(ICurrentUser currentUser, IPortfolioRepository portfolios, ITradeRepository trades, IDateTimeProvider clock)
    : IRequestHandler<DeletePortfolioCommand, Unit>
{
    public async Task<Unit> Handle(DeletePortfolioCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var owner = currentUser.RequireUserId();
        var portfolio = await portfolios.GetForUpdateAsync(request.Id, owner, includeDeleted: false, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException(PortfolioMessages.NotFound);
        PortfolioRules.EnsureVersion(portfolio, request.Version);

        if (await trades.PortfolioHasTradesAsync(portfolio.Id, includeDeleted: false, cancellationToken).ConfigureAwait(false))
        {
            throw new BusinessRuleException(TradeMessages.PortfolioHasTrades);
        }

        PortfolioRules.Domain(() => portfolio.Delete(owner, clock.UtcNow));
        await portfolios.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Unit.Value;
    }
}

/// <summary>Restores one of the signed-in user's deleted portfolios, unless an active one already has its name.</summary>
public sealed record RestorePortfolioCommand(Guid Id) : IRequest<Unit>;

public sealed class RestorePortfolioHandler(ICurrentUser currentUser, IPortfolioRepository portfolios, IDateTimeProvider clock)
    : IRequestHandler<RestorePortfolioCommand, Unit>
{
    public async Task<Unit> Handle(RestorePortfolioCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var owner = currentUser.RequireUserId();
        var portfolio = await portfolios.GetForUpdateAsync(request.Id, owner, includeDeleted: true, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException(PortfolioMessages.NotFound);
        if (!portfolio.IsDeleted)
        {
            throw new BusinessRuleException("This portfolio isn't deleted.");
        }

        if (await portfolios.FindActiveNameAsync(owner, portfolio.Name, portfolio.Id, cancellationToken).ConfigureAwait(false) is { } existing)
        {
            throw new BusinessRuleException(PortfolioMessages.RestoreNameClash(existing));
        }

        PortfolioRules.Domain(() => portfolio.Restore(clock.UtcNow));
        await portfolios.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Unit.Value;
    }
}

/// <summary>Validation rules and helpers shared by the portfolio commands.</summary>
internal static class PortfolioRules
{
    public static void Name<T>(IRuleBuilderInitial<T, string> rule) =>
        rule.Cascade(CascadeMode.Stop)
            .Must(n => !string.IsNullOrWhiteSpace(n)).WithMessage("Name is required.")
            .Must(n => n.Trim().Length <= PortfolioName.MaxLength).WithMessage($"Name can't be longer than {PortfolioName.MaxLength} characters.");

    public static void CurrencyCode<T>(IRuleBuilderInitial<T, string> rule) =>
        rule.Must(c => Currency.TryFromCode(c, out _)).WithMessage("Choose a supported currency.");

    /// <summary>The balance rule for the chosen currency. With an unknown currency only the bounds are checked.</summary>
    public static string? BalanceError(decimal balance, string? currencyCode)
    {
        if (Currency.TryFromCode(currencyCode, out var currency))
        {
            return Portfolio.CheckStartingBalance(balance, currency);
        }

        var error = Portfolio.CheckStartingBalance(balance, Currency.Default);
        return error == Currency.Default.DecimalPlacesRule() ? null : error;
    }

    public static void EnsureVersion(Portfolio portfolio, uint expected)
    {
        if (portfolio.Version != expected)
        {
            throw new ConcurrencyException(PortfolioMessages.ChangedElsewhere);
        }
    }

    /// <summary>Runs a domain call; a broken invariant becomes a user-facing business rule error.</summary>
    public static T Domain<T>(Func<T> action)
    {
        try
        {
            return action();
        }
        catch (DomainException ex)
        {
            throw new BusinessRuleException(ex.Message, ex);
        }
    }

    public static void Domain(Action action) => Domain(() =>
    {
        action();
        return true;
    });
}
