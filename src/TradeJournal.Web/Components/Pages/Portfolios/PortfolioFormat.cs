using System.Globalization;
using TradeJournal.Domain.Portfolios;

namespace TradeJournal.Web.Components.Pages.Portfolios;

public static class PortfolioFormat
{
    public const string Hidden = "Hidden";

    /// <summary>The amount with the currency's decimal places, or "Hidden" when the server sent no value.</summary>
    public static string Balance(decimal? amount, string currencyCode)
    {
        if (amount is not { } value)
        {
            return Hidden;
        }

        var places = Currency.TryFromCode(currencyCode, out var currency) ? currency.MinorUnits : 2;
        return value.ToString("N" + places.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
    }
}
