using System.Reflection;
using NetArchTest.Rules;

namespace TradeJournal.Architecture.Tests;

/// <summary>Acceptance criterion 14: Domain &lt;- Application &lt;- Infrastructure / Web.</summary>
public sealed class DependencyRuleTests
{
    private static readonly Assembly Domain = typeof(TradeJournal.Domain.Auditing.AuditEntry).Assembly;
    private static readonly Assembly Application = typeof(TradeJournal.Application.DependencyInjection).Assembly;
    private static readonly Assembly Infrastructure = typeof(TradeJournal.Infrastructure.DependencyInjection).Assembly;
    private static readonly Assembly Web = typeof(TradeJournal.Web.Components.App).Assembly;

    private static readonly string[] ForbiddenFrameworks =
    [
        "Microsoft.EntityFrameworkCore",
        "Microsoft.AspNetCore.Identity",
        "Microsoft.Extensions.Identity",
        "MudBlazor",
        "Npgsql",
    ];

    public static TheoryData<string> InnerLayers => new() { "Domain", "Application" };

    [Theory]
    [MemberData(nameof(InnerLayers))]
    public void Inner_layers_have_no_dependency_on_ef_core_identity_or_mudblazor(string layer)
    {
        var assembly = layer == "Domain" ? Domain : Application;

        var result = Types.InAssembly(assembly).ShouldNot().HaveDependencyOnAny(ForbiddenFrameworks).GetResult();

        result.IsSuccessful.Should().BeTrue("these types break the rule: " + string.Join(", ", result.FailingTypeNames ?? []));
    }

    [Theory]
    [MemberData(nameof(InnerLayers))]
    public void Inner_layers_do_not_reference_forbidden_assemblies(string layer)
    {
        var assembly = layer == "Domain" ? Domain : Application;

        assembly.GetReferencedAssemblies().Select(a => a.Name!)
            .Should().NotContain(name => ForbiddenFrameworks.Any(f => name.StartsWith(f, StringComparison.Ordinal)))
            .And.NotContain(name => name.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal));
    }

    [Fact]
    public void Domain_depends_on_nothing_but_the_base_library()
    {
        Domain.GetReferencedAssemblies().Select(a => a.Name)
            .Should().OnlyContain(name => name == "System.Runtime" || name == "System.Collections.Concurrent" || name == "System.Collections" || name == "System.Linq" || name == "netstandard");

        Types.InAssembly(Domain).ShouldNot()
            .HaveDependencyOnAny("TradeJournal.Application", "TradeJournal.Infrastructure", "TradeJournal.Web")
            .GetResult().IsSuccessful.Should().BeTrue();
    }

    [Fact]
    public void Application_does_not_depend_on_outer_layers()
    {
        Types.InAssembly(Application).ShouldNot()
            .HaveDependencyOnAny("TradeJournal.Infrastructure", "TradeJournal.Web")
            .GetResult().IsSuccessful.Should().BeTrue();
    }

    [Fact]
    public void Infrastructure_does_not_depend_on_web()
    {
        Types.InAssembly(Infrastructure).ShouldNot()
            .HaveDependencyOn("TradeJournal.Web")
            .GetResult().IsSuccessful.Should().BeTrue();
        Infrastructure.GetReferencedAssemblies().Select(a => a.Name).Should().NotContain("MudBlazor");
    }

    [Fact]
    public void Web_is_the_composition_root()
    {
        Web.GetReferencedAssemblies().Select(a => a.Name).Should().Contain("TradeJournal.Application");
    }
}
