using TradeJournal.Application.Exceptions;
using TradeJournal.Application.Messaging;
using TradeJournal.Application.Portfolios;
using TradeJournal.Application.Tests.Support;

namespace TradeJournal.Application.Tests;

/// <summary>Plan tasks 6 to 9 over the real pipeline with in-memory fakes (acceptance criteria 1 to 11 and 13).</summary>
public sealed class PortfolioRequestTests
{
    private readonly FakeCurrentUser _user = FakeCurrentUser.User();
    private readonly AppHarness _app;

    public PortfolioRequestTests() => _app = new AppHarness(_user);

    private Guid Me => _user.UserId!.Value;

    [Fact]
    public async Task Create_stores_the_portfolio_for_the_signed_in_user_and_list_returns_it()
    {
        var id = await _app.Dispatcher.Send(new CreatePortfolioCommand("  Main  ", "usd", 25_000.00m));

        var stored = _app.Portfolios.Items.Single();
        stored.Id.Should().Be(id);
        stored.OwnerUserId.Should().Be(Me);
        stored.Name.Should().Be("Main");
        stored.CurrencyCode.Should().Be("USD");
        stored.StartingBalance.Should().Be(25_000m);
        stored.CreatedAtUtc.Should().Be(_app.Clock.UtcNow);
        _app.Portfolios.Saves.Should().Be(1);

        var list = await _app.Dispatcher.Send(new ListMyPortfoliosQuery());
        list.Should().ContainSingle().Which.Should().BeEquivalentTo(new
        {
            Id = id,
            Name = "Main",
            CurrencyCode = "USD",
            StartingBalance = (decimal?)25_000m,
            AmountsHidden = false,
            IsDeleted = false,
        });
    }

    public static TheoryData<string, string, decimal, string, string> InvalidCreates => new()
    {
        { "", "USD", 100m, "Name", "Name is required." },
        { "   ", "USD", 100m, "Name", "Name is required." },
        { new string('x', 101), "USD", 100m, "Name", "Name can't be longer than 100 characters." },
        { "Main", "XYZ", 100m, "CurrencyCode", "Choose a supported currency." },
        { "Main", "", 100m, "CurrencyCode", "Choose a supported currency." },
        { "Main", "USD", 0m, "StartingBalance", "Starting balance must be more than 0." },
        { "Main", "USD", -10m, "StartingBalance", "Starting balance must be more than 0." },
        { "Main", "USD", 1_000_000_000.01m, "StartingBalance", "Starting balance can't be more than 1,000,000,000." },
        { "Main", "USD", 10.123m, "StartingBalance", "USD amounts can't have more than 2 decimal places." },
        { "Main", "JPY", 10.5m, "StartingBalance", "JPY amounts can't have decimal places." },
    };

    [Theory]
    [MemberData(nameof(InvalidCreates))]
    public async Task Invalid_creates_are_rejected_with_a_field_message_and_nothing_is_saved(string name, string currency, decimal balance, string field, string message)
    {
        var act = () => _app.Dispatcher.Send(new CreatePortfolioCommand(name, currency, balance));

        var ex = (await act.Should().ThrowAsync<RequestValidationException>()).Which;
        ex.Errors.Should().ContainKey(field).WhoseValue.Should().Contain(message);
        _app.Portfolios.Items.Should().BeEmpty();
        _app.Portfolios.Saves.Should().Be(0);
    }

    [Fact]
    public async Task An_unknown_currency_with_extra_decimals_reports_only_the_currency()
    {
        var act = () => _app.Dispatcher.Send(new CreatePortfolioCommand("Main", "XYZ", 10.123m));

        var ex = (await act.Should().ThrowAsync<RequestValidationException>()).Which;
        ex.Errors.Keys.Should().Equal("CurrencyCode");
    }

    [Theory]
    [InlineData("main")]
    [InlineData("  MAIN ")]
    public async Task A_duplicate_active_name_is_refused_on_create(string name)
    {
        _app.Portfolios.Seed(Me, "Main");

        var act = () => _app.Dispatcher.Send(new CreatePortfolioCommand(name, "USD", 100m));

        await act.Should().ThrowAsync<BusinessRuleException>().WithMessage("You already have a portfolio named Main.");
        _app.Portfolios.Items.Should().ContainSingle();
    }

    [Fact]
    public async Task A_duplicate_active_name_is_refused_on_rename()
    {
        _app.Portfolios.Seed(Me, "Main");
        var other = _app.Portfolios.Seed(Me, "Swing");

        var act = () => _app.Dispatcher.Send(new UpdatePortfolioCommand(other.Id, "MAIN", "USD", null, other.Version));

        await act.Should().ThrowAsync<BusinessRuleException>().WithMessage("You already have a portfolio named Main.");
        other.Name.Should().Be("Swing");
    }

    [Fact]
    public async Task Renaming_to_a_different_case_of_its_own_name_is_allowed()
    {
        var p = _app.Portfolios.Seed(Me, "Main");

        await _app.Dispatcher.Send(new UpdatePortfolioCommand(p.Id, "MAIN", "USD", null, p.Version));

        p.Name.Should().Be("MAIN");
    }

    [Fact]
    public async Task A_name_used_only_by_a_deleted_portfolio_is_free()
    {
        _app.Portfolios.Seed(Me, "Main", deleted: true);

        await _app.Dispatcher.Send(new CreatePortfolioCommand("Main", "USD", 100m));

        _app.Portfolios.Items.Count(p => p.Name == "Main" && !p.IsDeleted).Should().Be(1);
    }

    [Fact]
    public async Task Another_users_portfolio_name_does_not_clash()
    {
        _app.Portfolios.Seed(Guid.NewGuid(), "Main");

        await _app.Dispatcher.Send(new CreatePortfolioCommand("Main", "USD", 100m));

        _app.Portfolios.Items.Should().HaveCount(2);
    }

    [Fact]
    public async Task Update_saves_the_changes_and_moves_updated_at()
    {
        var p = _app.Portfolios.Seed(Me, "Main", 25_000m);
        _app.Clock.UtcNow = _app.Clock.UtcNow.AddDays(1);

        await _app.Dispatcher.Send(new UpdatePortfolioCommand(p.Id, "Long term", "EUR", 30_000m, p.Version));

        p.Name.Should().Be("Long term");
        p.CurrencyCode.Should().Be("EUR");
        p.StartingBalance.Should().Be(30_000m);
        p.UpdatedAtUtc.Should().Be(_app.Clock.UtcNow);
        _app.Portfolios.Saves.Should().Be(1);
    }

    [Fact]
    public async Task An_update_without_a_balance_keeps_the_stored_balance()
    {
        var p = _app.Portfolios.Seed(Me, "Main", 12_345.67m);

        await _app.Dispatcher.Send(new UpdatePortfolioCommand(p.Id, "Renamed", "USD", null, p.Version));

        p.Name.Should().Be("Renamed");
        p.StartingBalance.Should().Be(12_345.67m);
    }

    [Fact]
    public async Task An_update_that_changes_nothing_saves_nothing()
    {
        var p = _app.Portfolios.Seed(Me, "Main", 100m);

        await _app.Dispatcher.Send(new UpdatePortfolioCommand(p.Id, "Main", "USD", 100m, p.Version));

        _app.Portfolios.Saves.Should().Be(0);
    }

    [Fact]
    public async Task A_currency_change_that_breaks_the_stored_balance_is_refused_with_a_message()
    {
        var p = _app.Portfolios.Seed(Me, "Main", 100.50m);

        var act = () => _app.Dispatcher.Send(new UpdatePortfolioCommand(p.Id, "Main", "JPY", null, p.Version));

        await act.Should().ThrowAsync<BusinessRuleException>().WithMessage("JPY amounts can't have decimal places.");
        p.CurrencyCode.Should().Be("USD");
    }

    [Fact]
    public async Task A_stale_version_is_refused_as_changed_elsewhere()
    {
        var p = _app.Portfolios.Seed(Me, "Main");
        var loaded = await _app.Dispatcher.Send(new GetMyPortfolioQuery(p.Id));
        await _app.Dispatcher.Send(new UpdatePortfolioCommand(p.Id, "From tab one", "USD", null, loaded.Version));

        var act = () => _app.Dispatcher.Send(new UpdatePortfolioCommand(p.Id, "From tab two", "USD", null, loaded.Version));

        await act.Should().ThrowAsync<ConcurrencyException>().WithMessage("*changed somewhere else*");
        p.Name.Should().Be("From tab one");

        var deleteAct = () => _app.Dispatcher.Send(new DeletePortfolioCommand(p.Id, loaded.Version));
        await deleteAct.Should().ThrowAsync<ConcurrencyException>();
        p.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task Delete_soft_deletes_and_restore_brings_it_back()
    {
        var p = _app.Portfolios.Seed(Me, "Main");

        await _app.Dispatcher.Send(new DeletePortfolioCommand(p.Id, p.Version));

        p.IsDeleted.Should().BeTrue();
        p.DeletedByUserId.Should().Be(Me);
        p.DeletedAtUtc.Should().Be(_app.Clock.UtcNow);
        (await _app.Dispatcher.Send(new ListMyPortfoliosQuery())).Should().BeEmpty();
        (await _app.Dispatcher.Send(new ListMyPortfoliosQuery(IncludeDeleted: true))).Should().ContainSingle().Which.IsDeleted.Should().BeTrue();

        await _app.Dispatcher.Send(new RestorePortfolioCommand(p.Id));

        p.IsDeleted.Should().BeFalse();
        (await _app.Dispatcher.Send(new ListMyPortfoliosQuery())).Should().ContainSingle();
    }

    [Fact]
    public async Task Restore_is_refused_when_an_active_portfolio_has_the_name()
    {
        var deleted = _app.Portfolios.Seed(Me, "Main", deleted: true);
        _app.Portfolios.Seed(Me, "MAIN");

        var act = () => _app.Dispatcher.Send(new RestorePortfolioCommand(deleted.Id));

        await act.Should().ThrowAsync<BusinessRuleException>().WithMessage("You already have a portfolio named MAIN. Rename one*");
        deleted.IsDeleted.Should().BeTrue();
        _app.Portfolios.Saves.Should().Be(0);
    }

    [Fact]
    public async Task Restoring_an_active_portfolio_is_refused()
    {
        var p = _app.Portfolios.Seed(Me, "Main");

        var act = () => _app.Dispatcher.Send(new RestorePortfolioCommand(p.Id));

        await act.Should().ThrowAsync<BusinessRuleException>();
    }

    [Fact]
    public async Task A_deleted_portfolio_is_not_found_for_get_update_or_a_second_delete()
    {
        var p = _app.Portfolios.Seed(Me, "Main", deleted: true);

        await ((Func<Task>)(() => _app.Dispatcher.Send(new GetMyPortfolioQuery(p.Id)))).Should().ThrowAsync<NotFoundException>();
        await ((Func<Task>)(() => _app.Dispatcher.Send(new UpdatePortfolioCommand(p.Id, "X", "USD", null, p.Version)))).Should().ThrowAsync<NotFoundException>();
        await ((Func<Task>)(() => _app.Dispatcher.Send(new DeletePortfolioCommand(p.Id, p.Version)))).Should().ThrowAsync<NotFoundException>();
        p.Name.Should().Be("Main");
        _app.Portfolios.Saves.Should().Be(0);
    }

    [Fact]
    public async Task Hide_dollar_amounts_nulls_the_balance_in_every_dto()
    {
        var p = _app.Portfolios.Seed(Me, "Main", 25_000m);
        _app.Portfolios.Seed(Me, "Old", 5_000m, deleted: true);
        _app.Preferences.Hide[Me] = true;

        var list = await _app.Dispatcher.Send(new ListMyPortfoliosQuery(IncludeDeleted: true));
        var one = await _app.Dispatcher.Send(new GetMyPortfolioQuery(p.Id));

        list.Should().HaveCount(2).And.OnlyContain(d => d.StartingBalance == null && d.AmountsHidden);
        one.StartingBalance.Should().BeNull();
        one.AmountsHidden.Should().BeTrue();
    }

    [Fact]
    public async Task With_hiding_off_the_balance_is_sent()
    {
        var p = _app.Portfolios.Seed(Me, "Main", 25_000m);
        _app.Preferences.Hide[Me] = false;

        var one = await _app.Dispatcher.Send(new GetMyPortfolioQuery(p.Id));

        one.StartingBalance.Should().Be(25_000m);
        one.AmountsHidden.Should().BeFalse();
    }

    [Fact]
    public async Task Supported_currencies_are_listed()
    {
        var codes = await _app.Dispatcher.Send(new ListSupportedCurrenciesQuery());

        codes.Should().HaveCount(10).And.Contain(["USD", "JPY", "INR"]);
        codes[0].Should().Be("USD");
    }

    [Fact]
    public async Task Anonymous_callers_are_refused_before_anything_runs()
    {
        var app = new AppHarness(FakeCurrentUser.Anonymous);

        var act = () => app.Dispatcher.Send(new CreatePortfolioCommand("Main", "USD", 100m));

        await act.Should().ThrowAsync<ForbiddenException>();
        app.Portfolios.Items.Should().BeEmpty();
    }
}
