using FluentAssertions;
using NetArchTest.Rules;
using Xunit;

namespace Billing.Tests;

public class ArchitectureTests
{
    private static Types All => Types.InAssembly(typeof(Program).Assembly);

    [Fact] public void Domain_has_no_outward_dependencies() =>
        All.That().ResideInNamespace("Billing.Domain").ShouldNot()
            .HaveDependencyOnAny("Billing.Application", "Billing.Infrastructure", "Billing.Presentation", "Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore", "MediatR")
            .GetResult().IsSuccessful.Should().BeTrue();

    [Fact] public void Application_does_not_depend_on_outer_layers() =>
        All.That().ResideInNamespace("Billing.Application").ShouldNot()
            .HaveDependencyOnAny("Billing.Infrastructure", "Billing.Presentation", "Microsoft.AspNetCore")
            .GetResult().IsSuccessful.Should().BeTrue();
}
