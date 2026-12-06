using Calculations;
using NSubstitute;
using Xunit;

namespace UnitTests;

/// <summary>
/// rules.md R8. The tax-rate provider is the calculator's only dependency, and the only thing mocked in this
/// repository: these tests care about how the calculator talks to it (asked or not, missing rate), which a
/// mock shows directly. Everything else uses the real classes.
/// </summary>
public class TaxTests
{
    private readonly ITaxRateProvider _rates = Substitute.For<ITaxRateProvider>();
    private InvoiceCalculator Calculator => new(_rates);

    [Fact]
    public void Tax_uses_the_rate_for_the_country_and_is_rounded()   // R8a
    {
        _rates.GetRate("XX").Returns(0.075m);
        var result = Calculator.Calculate(A.Request(lines: [A.Line(10.10m, 1)], country: "XX", taxExempt: false));
        Assert.Equal(0.075m, result.TaxRate);
        Assert.Equal(0.76m, result.Tax);      // 10.10 * 0.075 = 0.7575 -> 0.76
        Assert.Equal(10.86m, result.Total);
        _rates.Received(1).GetRate("XX");
    }

    [Fact]
    public void Tax_is_charged_on_the_net_after_discount()   // R8a with R9
    {
        _rates.GetRate("XX").Returns(0.10m);
        var result = Calculator.Calculate(A.Request(lines: [A.Line(100.00m, 1)], coupon: "TENOFF", country: "XX", taxExempt: false));
        Assert.Equal(9.00m, result.Tax);      // 10% of 90.00, not of 100.00
    }

    [Fact]
    public void Exempt_customer_pays_no_tax_and_the_provider_is_not_asked()   // R8b
    {
        var result = Calculator.Calculate(A.Request(country: "XX", taxExempt: true));
        Assert.Equal(0m, result.Tax);
        Assert.Equal(0m, result.TaxRate);
        _rates.DidNotReceiveWithAnyArgs().GetRate(default!);
    }

    [Fact]
    public void Exempt_customer_from_an_unknown_country_is_accepted()   // R8b over R8c
    {
        _rates.GetRate(Arg.Any<string>()).Returns((decimal?)null);
        var result = Calculator.Calculate(A.Request(country: "ZZ", taxExempt: true));
        Assert.Equal(result.Net, result.Total);
    }

    [Fact]
    public void Unknown_country_is_rejected()   // R8c
    {
        _rates.GetRate(Arg.Any<string>()).Returns((decimal?)null);
        var ex = Assert.Throws<InvoiceValidationException>(() => Calculator.Calculate(A.Request(country: "ZZ", taxExempt: false)));
        Assert.Equal("R8c", Assert.Single(ex.Errors).Rule);
    }

    [Fact]
    public void Provider_is_not_asked_when_the_request_is_already_invalid()
    {
        Assert.Throws<InvoiceValidationException>(() => Calculator.Calculate(A.Request(lines: [], taxExempt: false)));
        _rates.DidNotReceiveWithAnyArgs().GetRate(default!);
    }
}

/// <summary>The real rate table, so the static data is covered too.</summary>
public class StaticTaxRatesTests
{
    [Theory]
    [InlineData("DE", 0.19)]
    [InlineData("de", 0.19)]
    [InlineData("FR", 0.20)]
    [InlineData("GB", 0.20)]
    [InlineData("AZ", 0.18)]
    public void Known_country_has_its_rate(string country, double rate) =>
        Assert.Equal((decimal)rate, new StaticTaxRates().GetRate(country));

    [Theory]
    [InlineData("US")]
    [InlineData("")]
    public void Unknown_country_has_no_rate(string country) => Assert.Null(new StaticTaxRates().GetRate(country));
}
