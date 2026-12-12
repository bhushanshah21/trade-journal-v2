using System.Globalization;
using TradeJournal.Domain.Common;

namespace TradeJournal.Domain.Settings;

/// <summary>Number of target rows a trade can have. An integer from 1 to 10, default 3.</summary>
public readonly record struct TradeTargetCount
{
    public const int Min = 1;
    public const int Max = 10;
    public const int DefaultValue = 3;

    private TradeTargetCount(int value) => Value = value;

    public int Value { get; }

    public static TradeTargetCount Default => new(DefaultValue);

    public static bool IsValid(int value) => value is >= Min and <= Max;

    public static TradeTargetCount Create(int value)
    {
        if (!IsValid(value))
        {
            throw new DomainException($"The number of trade targets must be between {Min} and {Max}.");
        }

        return new TradeTargetCount(value);
    }

    /// <summary>Parses a stored setting value; falls back to the default when missing or invalid.</summary>
    public static TradeTargetCount FromStoredValue(string? stored) =>
        int.TryParse(stored, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) && IsValid(value)
            ? new TradeTargetCount(value)
            : Default;

    public string ToStoredValue() => Value.ToString(CultureInfo.InvariantCulture);

    public override string ToString() => ToStoredValue();
}
