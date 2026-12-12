using System.Globalization;
using TradeJournal.Domain.Auditing;
using TradeJournal.Domain.Common;

namespace TradeJournal.Domain.Portfolios;

/// <summary>
/// A user's portfolio: a name, a currency and a starting balance. Owned by one user for life, soft-deleted,
/// audited. Values are stored as plain properties so the audit trail captures each field by name and
/// <see cref="StartingBalance"/> is redacted when the owner hides dollar amounts.
/// </summary>
public sealed class Portfolio : IAuditable, IOwnedByUser, ISoftDeletable
{
    /// <summary>The largest starting balance accepted.</summary>
    public const decimal MaxStartingBalance = 1_000_000_000m;

    private Portfolio()
    {
    }

    public Portfolio(Guid ownerUserId, PortfolioName name, Currency currency, decimal startingBalance, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(currency);
        if (ownerUserId == Guid.Empty)
        {
            throw new DomainException("A portfolio needs an owner.");
        }

        EnsureValidBalance(startingBalance, currency);

        Id = Guid.CreateVersion7(nowUtc);
        OwnerUserId = ownerUserId;
        Name = name.Value;
        CurrencyCode = currency.Code;
        StartingBalance = startingBalance;
        CreatedAtUtc = nowUtc;
        UpdatedAtUtc = nowUtc;
    }

    public Guid Id { get; private set; }

    public Guid OwnerUserId { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public string CurrencyCode { get; private set; } = string.Empty;

    [Money]
    public decimal StartingBalance { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public bool IsDeleted { get; private set; }

    public DateTimeOffset? DeletedAtUtc { get; private set; }

    public Guid? DeletedByUserId { get; private set; }

    /// <summary>Row version for optimistic concurrency (PostgreSQL xmin). Set by the database; not audited.</summary>
    [AuditIgnore]
    public uint Version { get; private set; }

    public Currency Currency => Currency.FromCode(CurrencyCode);

    public void Rename(PortfolioName name, DateTimeOffset nowUtc) => Edit(name, Currency, null, nowUtc);

    public void ChangeCurrency(Currency currency, DateTimeOffset nowUtc) => Edit(PortfolioName.Create(Name), currency, null, nowUtc);

    public void ChangeStartingBalance(decimal startingBalance, DateTimeOffset nowUtc) =>
        Edit(PortfolioName.Create(Name), Currency, startingBalance, nowUtc);

    /// <summary>
    /// Changes several fields at once, checking the final combination (for example a new balance in a new currency).
    /// A null <paramref name="startingBalance"/> keeps the stored one. <see cref="UpdatedAtUtc"/> moves only when
    /// something changed.
    /// </summary>
    /// <returns>True when anything changed.</returns>
    public bool Edit(PortfolioName name, Currency currency, decimal? startingBalance, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(currency);
        EnsureNotDeleted();

        var balance = startingBalance ?? StartingBalance;
        EnsureValidBalance(balance, currency);

        var changed = !string.Equals(Name, name.Value, StringComparison.Ordinal)
            || !string.Equals(CurrencyCode, currency.Code, StringComparison.Ordinal)
            || StartingBalance != balance;
        if (!changed)
        {
            return false;
        }

        Name = name.Value;
        CurrencyCode = currency.Code;
        StartingBalance = balance;
        UpdatedAtUtc = nowUtc;
        return true;
    }

    public void Delete(Guid byUserId, DateTimeOffset nowUtc)
    {
        EnsureNotDeleted();
        if (byUserId == Guid.Empty)
        {
            throw new DomainException("The user deleting the portfolio is required.");
        }

        IsDeleted = true;
        DeletedAtUtc = nowUtc;
        DeletedByUserId = byUserId;
        UpdatedAtUtc = nowUtc;
    }

    public void Restore(DateTimeOffset nowUtc)
    {
        if (!IsDeleted)
        {
            throw new DomainException("Only a deleted portfolio can be restored.");
        }

        IsDeleted = false;
        DeletedAtUtc = null;
        DeletedByUserId = null;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>Checks a starting balance against the rules for <paramref name="currency"/>.</summary>
    /// <returns>A user-facing message, or null when the balance is valid.</returns>
    public static string? CheckStartingBalance(decimal startingBalance, Currency currency)
    {
        ArgumentNullException.ThrowIfNull(currency);
        if (startingBalance <= 0)
        {
            return "Starting balance must be more than 0.";
        }

        if (startingBalance > MaxStartingBalance)
        {
            return string.Create(CultureInfo.InvariantCulture, $"Starting balance can't be more than {MaxStartingBalance:N0}.");
        }

        return currency.AllowsDecimalPlacesOf(startingBalance) ? null : currency.DecimalPlacesRule();
    }

    private static void EnsureValidBalance(decimal startingBalance, Currency currency)
    {
        if (CheckStartingBalance(startingBalance, currency) is { } error)
        {
            throw new DomainException(error);
        }
    }

    private void EnsureNotDeleted()
    {
        if (IsDeleted)
        {
            throw new DomainException("A deleted portfolio can't be changed.");
        }
    }
}
