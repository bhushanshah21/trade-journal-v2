using FluentValidation;
using TradeJournal.Application.Exceptions;
using TradeJournal.Domain.Common;
using TradeJournal.Domain.Portfolios;
using TradeJournal.Domain.Trades;

namespace TradeJournal.Application.Trades;

/// <summary>A target row as typed: blank rows have neither a price nor a %.</summary>
public sealed record TargetRow(int Number, decimal? Price, decimal? Percent);

/// <summary>The first entry fill when a trade is created as already entered. The side is the trade's entry side.</summary>
public sealed record FirstFillInput(decimal Quantity, decimal Price, decimal Fees, DateTimeOffset ExecutedAtUtc);

/// <summary>Validation rules and helpers shared by the trade commands.</summary>
internal static class TradeRules
{
    public const string TargetsField = "Targets";
    public const string InitialStopField = "InitialStop";
    public const string PlannedEntryField = "PlannedEntryPrice";

    public static void Symbol<T>(IRuleBuilderInitial<T, string> rule) =>
        rule.Custom((value, context) =>
        {
            if (TradeJournal.Domain.Trades.Symbol.Check(value) is { } error)
            {
                context.AddFailure(error);
            }
        });

    public static void Price<T>(IRuleBuilderInitial<T, decimal> rule, string label) =>
        rule.Custom((value, context) =>
        {
            if (TradeJournal.Domain.Trades.Price.Check(value, label) is { } error)
            {
                context.AddFailure(error);
            }
        });

    public static void OptionalPrice<T>(IRuleBuilderInitial<T, decimal?> rule, string label) =>
        rule.Custom((value, context) =>
        {
            if (value is { } v && TradeJournal.Domain.Trades.Price.Check(v, label) is { } error)
            {
                context.AddFailure(error);
            }
        });

    public static void Quantity<T>(IRuleBuilderInitial<T, decimal?> rule) =>
        rule.Custom((value, context) =>
        {
            if (value is { } v && TradeJournal.Domain.Trades.Quantity.Check(v) is { } error)
            {
                context.AddFailure(error);
            }
        });

    public static void Quantity<T>(IRuleBuilderInitial<T, decimal> rule) =>
        rule.Custom((value, context) =>
        {
            if (TradeJournal.Domain.Trades.Quantity.Check(value) is { } error)
            {
                context.AddFailure(error);
            }
        });

    /// <summary>An option's quantity: a whole number of contracts, 1 to 1,000,000.</summary>
    public static void Contracts<T>(IRuleBuilderInitial<T, decimal> rule) =>
        rule.Custom((value, context) =>
        {
            if (ContractQuantity.Check(value) is { } error)
            {
                context.AddFailure(error);
            }
        });

    public static void Contracts<T>(IRuleBuilderInitial<T, decimal?> rule) =>
        rule.Custom((value, context) =>
        {
            if (value is { } v && ContractQuantity.Check(v) is { } error)
            {
                context.AddFailure(error);
            }
        });

    /// <summary>A defined reason other than Expired, which only Close as expired records.</summary>
    public static void Reason<T>(IRuleBuilderInitial<T, FillReason> rule) =>
        rule.Custom((value, context) =>
        {
            if (!Enum.IsDefined(value))
            {
                context.AddFailure("Choose a reason for the fill.");
            }
            else if (value == FillReason.Expired)
            {
                context.AddFailure(TradeMessages.UseCloseAsExpired);
            }
        });

    /// <summary>An option's quantity must be whole contracts; checked once the trade's instrument is known.</summary>
    public static void EnsureContracts(Trade trade, decimal? quantity, string field)
    {
        if (trade.IsOption && quantity is { } q && ContractQuantity.Check(q) is { } error)
        {
            throw Field(field, error);
        }
    }

    public static void Fees<T>(IRuleBuilderInitial<T, decimal> rule) =>
        rule.Custom((value, context) =>
        {
            if (TradeJournal.Domain.Trades.Fees.Check(value) is { } error)
            {
                context.AddFailure(error);
            }
        });

    public static void Fees<T>(IRuleBuilderInitial<T, decimal?> rule) =>
        rule.Custom((value, context) =>
        {
            if (value is { } v && TradeJournal.Domain.Trades.Fees.Check(v) is { } error)
            {
                context.AddFailure(error);
            }
        });

    public static void Rating<T>(IRuleBuilderInitial<T, int?> rule) =>
        rule.Custom((value, context) =>
        {
            if (value is { } v && TradeJournal.Domain.Trades.Rating.Check(v) is { } error)
            {
                context.AddFailure(error);
            }
        });

    public static void Setup<T>(IRuleBuilderInitial<T, string?> rule) =>
        rule.Custom((value, context) =>
        {
            if (TradeText.CheckSetup(value) is { } error)
            {
                context.AddFailure(error);
            }
        });

    public static void Notes<T>(IRuleBuilderInitial<T, string?> rule) =>
        rule.Custom((value, context) =>
        {
            if (TradeText.CheckNotes(value) is { } error)
            {
                context.AddFailure(error);
            }
        });

    /// <summary>Row values, completeness, unique numbers 1 to 10 and a total of at most 100%. All under "Targets".</summary>
    public static void Targets<T>(IRuleBuilderInitial<T, IReadOnlyList<TargetRow>> rule) =>
        rule.Custom((rows, context) =>
        {
            if (rows is null)
            {
                return;
            }

            if (TargetsError(rows) is { } error)
            {
                context.AddFailure(TargetsField, error);
            }
        });

    public static string? TargetsError(IReadOnlyList<TargetRow> rows)
    {
        if (rows.Any(r => r.Number is < TradeTarget.MinNumber or > TradeTarget.MaxNumber))
        {
            return $"Target numbers run from T{TradeTarget.MinNumber} to T{TradeTarget.MaxNumber}.";
        }

        if (rows.Select(r => r.Number).Distinct().Count() != rows.Count)
        {
            return "Each target number can only be used once.";
        }

        foreach (var row in rows.OrderBy(r => r.Number))
        {
            if (row.Price is null && row.Percent is null)
            {
                continue;
            }

            if (row.Price is null || row.Percent is null)
            {
                return $"T{row.Number} needs both a price and a %.";
            }

            if (TradeJournal.Domain.Trades.Price.Check(row.Price.Value, $"T{row.Number} price") is { } priceError)
            {
                return priceError;
            }

            if (TargetPercent.Check(row.Percent.Value) is { } percentError)
            {
                return $"T{row.Number}: {percentError}";
            }
        }

        var total = rows.Sum(r => r.Percent ?? 0m);
        return total > 100m
            ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Target %s add up to {total:0.##}%, which is more than 100%.")
            : null;
    }

    /// <summary>Turns valid rows into domain inputs (call after validation).</summary>
    public static IReadOnlyList<TargetInput> ToInputs(IReadOnlyList<TargetRow> rows) =>
        rows.Select(r => new TargetInput(
            r.Number,
            r.Price is { } p ? TradeJournal.Domain.Trades.Price.Create(p) : null,
            r.Percent is { } pc ? TargetPercent.Create(pc) : null)).ToList();

    /// <summary>Checks the number of target rows against the setting (or the rows the trade already has).</summary>
    public static void EnsureTargetRowCount(IReadOnlyList<TargetRow> rows, int allowed)
    {
        if (rows.Any(r => r.Number > allowed && (r.Price is not null || r.Percent is not null)))
        {
            throw Field(TargetsField, allowed == 1 ? "This trade can have 1 target." : $"This trade can have at most {allowed} targets.");
        }
    }

    /// <summary>Fees must fit the portfolio currency's decimal places.</summary>
    public static void EnsureFeesFit(decimal? fees, string currencyCode, string field)
    {
        if (fees is { } value && Currency.TryFromCode(currencyCode, out var currency) && !currency.AllowsDecimalPlacesOf(value))
        {
            throw Field(field, currency.DecimalPlacesRule().Replace(" amounts", " fees", StringComparison.Ordinal));
        }
    }

    public static void EnsureNotInFuture(DateTimeOffset executedAtUtc, DateTimeOffset nowUtc, string field)
    {
        if (executedAtUtc > nowUtc + Trade.FutureFillTolerance)
        {
            throw Field(field, "The fill time can't be in the future.");
        }
    }

    public static void EnsureVersion(Trade trade, uint expected)
    {
        if (trade.Version != expected)
        {
            throw new ConcurrencyException(TradeMessages.ChangedElsewhere);
        }
    }

    public static RequestValidationException Field(string field, string message) =>
        new(new Dictionary<string, string[]> { [field] = [message] });

    /// <summary>
    /// Runs a domain call; a broken invariant becomes a user-facing business rule error. The oversell message names the
    /// share count only when the owner shows dollar amounts.
    /// </summary>
    public static T Domain<T>(Func<T> action, bool amountsHidden)
    {
        try
        {
            return action();
        }
        catch (OversellException ex)
        {
            throw new BusinessRuleException(amountsHidden ? OversellException.MessageWithoutQuantity(ex.Direction) : ex.MessageWithQuantity(), ex);
        }
        catch (DomainException ex)
        {
            throw new BusinessRuleException(ex.Message, ex);
        }
    }

    /// <summary>Runs a domain call; a broken invariant becomes a validation error on <paramref name="field"/>.</summary>
    public static T OnField<T>(string field, Func<T> action)
    {
        try
        {
            return action();
        }
        catch (DomainException ex)
        {
            throw Field(field, ex.Message);
        }
    }
}
