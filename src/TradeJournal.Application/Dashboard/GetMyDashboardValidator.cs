using FluentValidation;

namespace TradeJournal.Application.Dashboard;

public sealed class GetMyDashboardValidator : AbstractValidator<GetMyDashboardQuery>
{
    public GetMyDashboardValidator()
    {
        RuleFor(q => q.Period).IsInEnum();
        RuleFor(q => q.TimeZoneId).MaximumLength(100);
    }
}
