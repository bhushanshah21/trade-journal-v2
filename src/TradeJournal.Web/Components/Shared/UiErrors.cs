using TradeJournal.Application.Exceptions;

namespace TradeJournal.Web.Components.Shared;

public static class UiErrors
{
    /// <summary>Exceptions that carry a user-facing message from the Application layer.</summary>
    public static bool IsExpected(Exception ex) =>
        ex is ForbiddenException or BusinessRuleException or RequestValidationException or NotFoundException or ConcurrencyException;
}
