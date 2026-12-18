using Microsoft.EntityFrameworkCore;
using TradeJournal.Application.Exceptions;
using TradeJournal.Application.Journal;
using TradeJournal.Application.Trades;
using TradeJournal.Domain.Journal;
using TradeJournal.Domain.Users;
using TradeJournal.Infrastructure.Tests.Support;
using static TradeJournal.Infrastructure.Tests.Support.JournalSeed;

namespace TradeJournal.Infrastructure.Tests;

/// <summary>Journal plan task 7 against PostgreSQL: labels created with a trade, reused, renamed and deleted (criteria 1, 2, 4, 5).</summary>
[Collection(PostgresCollection.Name)]
public sealed class JournalLabelFlowTests(PostgresFixture fixture)
{
    [Fact]
    public async Task Labels_are_created_with_the_trade_reused_renamed_and_deleted()
    {
        await using var host = await TestHost.CreateAsync(fixture);
        var a = await host.CreateUserAsync("a@example.com", roles: Roles.User);
        var portfolio = await PortfolioAsync(host, a);
        var first = await SendAsync(host, a, new CreateTradeCommand(
            portfolio, "AAPL", Domain.Trades.TradeDirection.Long, null, 100m, 95m, [], null, null, null, null, TagNames: ["Breakout", "Earnings"], MistakeNames: ["Moved stop"]));
        var second = await PlannedAsync(host, a, portfolio);

        await SendAsync(host, a, new SetTradeLabelsCommand(second, ["breakout ", "Gap"], [], await VersionAsync(host, a, second)));

        (await SendAsync(host, a, new GetMyTradeQuery(first))).Labels.Select(l => l.Name).Should().Equal("Breakout", "Earnings", "Moved stop");
        (await SendAsync(host, a, new GetMyTradeQuery(second))).Labels.Select(l => l.Name).Should().Equal("Breakout", "Gap");
        var listed = await SendAsync(host, a, new ListMyLabelsQuery());
        listed.Select(l => (l.Name, l.TradeCount)).Should().Equal(("Breakout", 2), ("Earnings", 1), ("Gap", 1), ("Moved stop", 1));

        var breakout = listed[0].Id;
        await FluentActions.Awaiting(() => SendAsync(host, a, new RenameLabelCommand(breakout, "GAP")))
            .Should().ThrowAsync<BusinessRuleException>().WithMessage("You already have a tag called Gap.");
        await SendAsync(host, a, new RenameLabelCommand(breakout, "Range breakout"));
        (await SendAsync(host, a, new GetMyTradeQuery(second))).Labels.Select(l => l.Name).Should().Equal("Gap", "Range breakout");

        await SendAsync(host, a, new DeleteLabelCommand(breakout));
        (await SendAsync(host, a, new GetMyTradeQuery(first))).Labels.Select(l => l.Name).Should().Equal("Earnings", "Moved stop");
        await using var raw = host.RawContext();
        (await raw.TradeLabels.CountAsync()).Should().Be(3);
        (await raw.TradeLabelLinks.CountAsync()).Should().Be(3);
    }
}
