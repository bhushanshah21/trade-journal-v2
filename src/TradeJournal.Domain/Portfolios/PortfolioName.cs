using TradeJournal.Domain.Common;

namespace TradeJournal.Domain.Portfolios;

/// <summary>A portfolio's name: trimmed, 1 to <see cref="MaxLength"/> characters.</summary>
public sealed record PortfolioName
{
    public const int MaxLength = 100;

    private PortfolioName(string value) => Value = value;

    public string Value { get; }

    /// <exception cref="DomainException">The name is empty or too long after trimming.</exception>
    public static PortfolioName Create(string? value)
    {
        var trimmed = value?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
        {
            throw new DomainException("A portfolio name is required.");
        }

        if (trimmed.Length > MaxLength)
        {
            throw new DomainException($"A portfolio name can't be longer than {MaxLength} characters.");
        }

        return new PortfolioName(trimmed);
    }

    public override string ToString() => Value;
}
