using TradeJournal.Application.Trades;

namespace TradeJournal.Web.Components.Pages.Trades;

/// <summary>An editable target row (T1, T2, ...).</summary>
public sealed class TargetRowModel(int number)
{
    public int Number { get; } = number;

    public decimal? Price { get; set; }

    public decimal? Percent { get; set; }

    public TargetRow ToRow() => new(Number, Price, Percent);

    public static List<TargetRowModel> Rows(int count, IEnumerable<TargetDto>? existing = null)
    {
        var rows = Enumerable.Range(1, count).Select(n => new TargetRowModel(n)).ToList();
        foreach (var target in existing ?? [])
        {
            if (target.Number >= 1 && target.Number <= rows.Count)
            {
                rows[target.Number - 1].Price = target.Price;
                rows[target.Number - 1].Percent = target.Percent;
            }
        }

        return rows;
    }

    public static decimal Total(IEnumerable<TargetRowModel> rows) => rows.Sum(r => r.Percent ?? 0m);
}
