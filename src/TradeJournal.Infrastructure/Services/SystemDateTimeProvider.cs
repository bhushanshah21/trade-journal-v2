using TradeJournal.Application.Abstractions;

namespace TradeJournal.Infrastructure.Services;

internal sealed class SystemDateTimeProvider(TimeProvider timeProvider) : IDateTimeProvider
{
    public DateTimeOffset UtcNow => timeProvider.GetUtcNow();
}
