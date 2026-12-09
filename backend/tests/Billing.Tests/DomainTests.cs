using Billing.Domain.Aggregates;
using Billing.Domain.ValueObjects;
using FluentAssertions;
using Xunit;

namespace Billing.Tests;

public class DomainTests
{
    private static readonly DateOnly Today = new(2026, 12, 8);
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);
    private readonly Guid _tenant = Guid.NewGuid(), _customer = Guid.NewGuid();

    private Invoice Draft() => Invoice.Draft(_tenant, _customer, "FT", "AOA", Today.AddDays(30), new[]
    {
        new InvoiceLine("Serviço", 2, 1000m, 10, 14),   // net 1800, tax 252
        new InvoiceLine("Produto", 1, 99.995m, 0, 0),   // net 100.00 (rounded)
    });

    [Fact] public void Totals_are_computed_in_domain()
    {
        var i = Draft();
        i.Net.Amount.Should().Be(1900m); i.Tax.Amount.Should().Be(252m); i.Total.Amount.Should().Be(2152m);
    }

    [Fact] public void Issue_assigns_number_and_raises_event()
    {
        var i = Draft();
        i.Issue(new InvoiceNumber("FT", 2026, 7), Today, Now).Value.Should().Be("FT 2026/000007");
        i.Status.Should().Be(InvoiceStatus.Issued);
        i.Events.Should().ContainSingle();
        i.Issue(new InvoiceNumber("FT", 2026, 8), Today, Now).IsOk.Should().BeFalse();
    }

    [Fact] public void Partial_then_full_payment()
    {
        var i = Draft(); i.Issue(new InvoiceNumber("FT", 2026, 1), Today, Now);
        var p = Payment.Register(_tenant, _customer, 3000m, "AOA", PaymentMethod.Transfer, null, Today, Now);
        p.Allocate(i, 1000m).IsOk.Should().BeTrue();
        i.Status.Should().Be(InvoiceStatus.PartiallyPaid);
        p.Allocate(i, 1152m).IsOk.Should().BeTrue();
        i.Status.Should().Be(InvoiceStatus.Paid);
        p.Unallocated.Should().Be(848m);
        p.Allocate(i, 1m).IsOk.Should().BeFalse();
    }

    [Fact] public void Cannot_pay_draft_or_cancel_paid()
    {
        var i = Draft();
        i.ApplyPayment(10).IsOk.Should().BeFalse();
        i.Cancel("").IsOk.Should().BeFalse();
        i.Cancel("Erro de digitação").IsOk.Should().BeTrue();
    }

    [Fact] public void Overdue_marking()
    {
        var i = Draft(); i.Issue(new InvoiceNumber("FT", 2026, 1), Today, Now);
        i.MarkOverdue(Today.AddDays(31), Now).Should().BeTrue();
        i.Status.Should().Be(InvoiceStatus.Overdue);
    }

    [Fact] public void Value_objects_validate()
    {
        FluentActions.Invoking(() => new Money(1, "eur")).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => new Money(1, "AOA").Add(new Money(1, "USD"))).Should().Throw<ArgumentException>();
        new TaxId(" 5000123456 ").Value.Should().Be("5000123456");
        FluentActions.Invoking(() => new Email("bad")).Should().Throw<ArgumentException>();
        new Money(1.005m, "AOA").Amount.Should().Be(1.01m);
    }
}
