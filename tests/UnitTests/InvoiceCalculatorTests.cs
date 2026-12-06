using Calculations;
using Xunit;

namespace UnitTests;

/// <summary>Whole invoices: R2 gross, R3-R5 discounts applied in order, R6 cap, R7 rounding, R8a tax, R9 totals.</summary>
public class InvoiceCalculatorTests
{
    // Expected values worked out by hand from rules.md (and checked with an independent Decimal script), not by
    // running this code.
    public static TheoryData<string, InvoiceRequest, InvoiceResult> WorkedExamples => new()
    {
        {
            "Gold + SPRING20 on large quantities hits the cap (R6) and is taxed at 19%",
            new InvoiceRequest([A.Line(12.50m, 100), A.Line(3.99m, 12), A.Line(20.00m, 1)], CustomerTier.Gold, "SPRING20", "DE", false),
            new InvoiceResult(1317.88m, 395.36m, true, false, 922.52m, 0.19m, 175.28m, 1097.80m)
        },
        {
            "Silver with a 5% volume line: discount 19.005 rounds to 19.01 (R7), tax 20%",
            new InvoiceRequest([A.Line(4.00m, 60), A.Line(1.10m, 5)], CustomerTier.Silver, null, "FR", false),
            new InvoiceResult(245.50m, 19.01m, false, false, 226.49m, 0.20m, 45.30m, 271.79m)
        },
        {
            "TENOFF on exactly 30.00 is 33%, capped to 9.00 (R5a + R6)",
            new InvoiceRequest([A.Line(30.00m, 1)], CustomerTier.Standard, "TENOFF", "DE", false),
            new InvoiceResult(30.00m, 9.00m, true, false, 21.00m, 0.19m, 3.99m, 24.99m)
        },
        {
            "TENOFF below the 30.00 minimum gives nothing and says so (R5a)",
            new InvoiceRequest([A.Line(29.99m, 1)], CustomerTier.Standard, "TENOFF", "DE", false),
            new InvoiceResult(29.99m, 0.00m, false, true, 29.99m, 0.19m, 5.70m, 35.69m)
        },
        {
            "TENOFF on a larger order is a plain 10.00 off",
            new InvoiceRequest([A.Line(100.00m, 1)], CustomerTier.Standard, "TENOFF", "DE", false),
            new InvoiceResult(100.00m, 10.00m, false, false, 90.00m, 0.19m, 17.10m, 107.10m)
        },
        {
            "Tax 0.045 rounds to 0.05 (R7 on tax)",
            new InvoiceRequest([A.Line(0.25m, 1)], CustomerTier.Standard, null, "AZ", false),
            new InvoiceResult(0.25m, 0.00m, false, false, 0.25m, 0.18m, 0.05m, 0.30m)
        },
        {
            "Silver 3% of 1.50 is 0.045, rounds to 0.05 (R7 on discount)",
            new InvoiceRequest([A.Line(1.50m, 1)], CustomerTier.Silver, null, "AZ", false),
            new InvoiceResult(1.50m, 0.05m, false, false, 1.45m, 0.18m, 0.26m, 1.71m)
        },
    };

    [Theory]
    [MemberData(nameof(WorkedExamples))]
    public void Worked_example(string because, InvoiceRequest request, InvoiceResult expected)
    {
        var actual = A.Calculate(request);
        Assert.True(expected == actual, $"{because}\n expected {expected}\n actual   {actual}");
    }

    [Fact]
    public void Gross_is_the_exact_sum_of_line_amounts()
    {
        var result = A.Calculate(A.Request(lines: [A.Line(0.10m, 3), A.Line(0.20m, 1)]));
        Assert.Equal(0.50m, result.Gross);   // 0.1 * 3 + 0.2 is exact in decimal (it would not be in double)
    }

    [Fact]
    public void Line_discounts_are_not_rounded_one_by_one()
    {
        // Each line: 1.17 x 10 = 11.70, 2% volume discount = 0.234. Three lines: 0.702, rounded once = 0.70.
        // Rounding each line first would give 0.23 x 3 = 0.69.
        var result = A.Calculate(A.Request(lines: [A.Line(1.17m, 10, "A"), A.Line(1.17m, 10, "B"), A.Line(1.17m, 10, "C")]));
        Assert.Equal(0.70m, result.Discount);
    }

    [Fact]
    public void Coupon_minimum_flag_is_only_set_for_TENOFF()
    {
        var spring = A.Calculate(A.Request(lines: [A.Line(5.00m, 1)], coupon: "SPRING20"));
        var none = A.Calculate(A.Request(lines: [A.Line(5.00m, 1)]));
        Assert.False(spring.CouponMinimumNotMet);
        Assert.False(none.CouponMinimumNotMet);
    }

    [Fact]
    public void TENOFF_minimum_is_checked_after_volume_and_tier_discounts()
    {
        // Gross 31.00, Gold 5% = 1.55, left 29.45: below 30.00, so no coupon, although gross is above it.
        var result = A.Calculate(A.Request(lines: [A.Line(31.00m, 1)], tier: CustomerTier.Gold, coupon: "TENOFF"));
        Assert.True(result.CouponMinimumNotMet);
        Assert.Equal(1.55m, result.Discount);
    }

    [Fact]
    public void Discount_just_under_the_cap_is_not_capped()
    {
        // TENOFF on 34.00: 10.00 is 29.4% of gross, under 30%.
        var result = A.Calculate(A.Request(lines: [A.Line(34.00m, 1)], coupon: "TENOFF"));
        Assert.False(result.DiscountCapped);
        Assert.Equal(10.00m, result.Discount);
    }

    [Fact]
    public void Free_items_only_give_a_zero_invoice()
    {
        var result = A.Calculate(A.Request(lines: [A.Line(0m, 5)], taxExempt: false, coupon: "TENOFF"));
        Assert.Equal(new InvoiceResult(0m, 0m, false, true, 0m, 0.19m, 0m, 0m), result);
    }
}
