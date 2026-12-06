using Calculations;
using Xunit;

namespace UnitTests;

/// <summary>
/// Tests added after the first Stryker run, for real gaps its survivors showed (docs/mutation-survivors.md).
/// These are not bug regressions: the code was right, the tests would not have noticed if it were wrong.
/// </summary>
public class GapTests
{
    // Survivors: "left * 0.20" -> "left / 0.20" and "gross - volume" -> "gross + volume". Every SPRING20 test either
    // hit the cap (where the coupon amount does not matter) or only checked a flag.
    [Theory]
    [InlineData(100.00, 1, 20.00)]   // no volume discount: 20% of 100.00
    [InlineData(10.00, 10, 21.60)]   // volume 2% of 100.00 = 2.00, left 98.00, SPRING20 19.60: 21.60, under the cap
    public void SPRING20_takes_20_percent_of_what_is_left_after_volume_and_tier(double unitPrice, int quantity, double expectedDiscount)
    {
        var result = A.Calculate(A.Request(lines: [A.Line((decimal)unitPrice, quantity)], coupon: "SPRING20"));
        Assert.False(result.DiscountCapped);
        Assert.Equal((decimal)expectedDiscount, result.Discount);
    }

    // Survivors: every error message replaced by "" and the R1i line number "i + 1" -> "i - 1". Only one test looked
    // at a message, so an API answering 400 with empty messages would have passed.
    public static TheoryData<string, InvoiceRequest, string> MessageCases => new()
    {
        { "R1a", A.Request(lines: []), "at least one line" },
        { "R1b", A.Request(lines: Enumerable.Range(1, 101).Select(i => A.Line(sku: $"S{i}")).ToList()), "101" },
        { "R1c", A.Request(lines: [A.Line(), A.Line(quantity: 0)]), "line 2" },
        { "R1d", A.Request(lines: [A.Line(), A.Line(quantity: 10_001)]), "line 2" },
        { "R1e", A.Request(lines: [A.Line(), A.Line(unitPrice: -1m)]), "line 2" },
        { "R1f", A.Request(lines: [A.Line(), A.Line(unitPrice: 1.005m)]), "line 2" },
        { "R1g", A.Request(coupon: "NOPE"), "NOPE" },
        { "R1h", A.Request(country: "DEU"), "DEU" },
        { "R1i", A.Request(lines: [A.Line(), A.Line(sku: "")]), "line 2" },
        { "R1j", A.Request(lines: [A.Line(), A.Line(unitPrice: 2_000_000m)]), "line 2" },
    };

    [Theory]
    [MemberData(nameof(MessageCases))]
    public void Error_message_says_what_was_wrong(string rule, InvoiceRequest request, string expectedText)
    {
        var ex = Assert.Throws<InvoiceValidationException>(() => A.Calculate(request));
        var error = Assert.Single(ex.Errors, e => e.Rule == rule);
        Assert.Contains(expectedText, error.Message);
    }

    [Fact]
    public void R8c_message_names_the_country()
    {
        var ex = Assert.Throws<InvoiceValidationException>(() =>
            A.Calculate(A.Request(country: "ZZ", taxExempt: false)));
        Assert.Contains("ZZ", Assert.Single(ex.Errors).Message);
    }
}
