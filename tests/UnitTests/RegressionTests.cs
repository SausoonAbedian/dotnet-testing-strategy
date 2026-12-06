using Calculations;
using Xunit;

namespace UnitTests;

/// <summary>
/// One named test per real bug found while building (docs/bugs-found.md). Each failed before its fix.
/// </summary>
public class RegressionTests
{
    // Bug 01: the calculator returned whatever decimal scale the arithmetic produced (1.500 x 2 = 3.000, rate 0.19),
    // while SQL Server returns decimal(18,2) and decimal(5,4) values (3.00, 0.1900). POST /invoices and
    // GET /invoices/{id} then showed the same invoice differently ("taxRate":0.20 vs 0.2000). Found by the
    // integration test Get_returns_what_post_returned.
    [Theory]
    [InlineData("1.500", 2, false)]   // gross would be 3.000
    [InlineData("1.5", 1, false)]     // gross would be 1.5
    [InlineData("4.00", 60, false)]
    [InlineData("10", 3, true)]
    public void Bug01_money_has_exactly_two_decimals_and_the_rate_four(string unitPrice, int quantity, bool exempt)
    {
        var price = decimal.Parse(unitPrice, System.Globalization.CultureInfo.InvariantCulture);
        var r = A.Calculate(A.Request(lines: [A.Line(price, quantity)], tier: CustomerTier.Silver, taxExempt: exempt));
        foreach (var (name, value) in new[] { ("gross", r.Gross), ("discount", r.Discount), ("net", r.Net), ("tax", r.Tax), ("total", r.Total) })
            Assert.True(value.Scale == 2, $"{name} = {value} has scale {value.Scale}");
        Assert.True(r.TaxRate.Scale == 4, $"taxRate = {r.TaxRate} has scale {r.TaxRate.Scale}");
    }
}
