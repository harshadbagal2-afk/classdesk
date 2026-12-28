using ClassDesk.Application.Features.Fees;
using ClassDesk.Domain.Enums;
using FluentAssertions;

namespace ClassDesk.UnitTests;

public sealed class Phase7UnitTests
{
    [Fact]
    public void FeeCalculator_Discounts_CapAtBaseAmount()
    {
        FeeCalculator.ComputeDiscountMinor(100000, DiscountValueType.Fixed, 25000, 0).Should().Be(25000);
        FeeCalculator.ComputeDiscountMinor(100000, DiscountValueType.Fixed, 250000, 0).Should().Be(100000);
        FeeCalculator.ComputeDiscountMinor(100000, DiscountValueType.Percent, 0, 10m).Should().Be(10000);
        FeeCalculator.ComputeDiscountMinor(100000, DiscountValueType.Percent, 0, 150m).Should().Be(100000);
    }

    [Fact]
    public void FeeCalculator_LateFine_And_StatusTransitions()
    {
        var due = new DateOnly(2026, 4, 10);
        var late = new DateOnly(2026, 4, 15);

        FeeCalculator.ComputeLateFineMinor(due, late, 0, 100000, 5000).Should().Be(25000); // 5 days * ₹50
        FeeCalculator.ComputeLateFineMinor(due, due, 0, 100000, 5000).Should().Be(0);
        FeeCalculator.ComputeLateFineMinor(due, late, 100000, 100000, 5000).Should().Be(0);

        FeeCalculator.ResolveStatus(100000, 100000, due, late).Should().Be(InvoiceStatus.Paid);
        FeeCalculator.ResolveStatus(100000, 50000, due, new DateOnly(2026, 4, 5)).Should().Be(InvoiceStatus.Partial);
        FeeCalculator.ResolveStatus(100000, 50000, due, late).Should().Be(InvoiceStatus.Overdue);
        FeeCalculator.ResolveStatus(100000, 0, due, new DateOnly(2026, 4, 5)).Should().Be(InvoiceStatus.Unpaid);
    }
}
