using Calculations;
using Xunit;

namespace UnitTests;

/// <summary>rules.md R1: invalid requests are rejected with the rule id, and every problem is reported.</summary>
public class ValidationTests
{
    public static TheoryData<string, InvoiceRequest> InvalidRequests => new()
    {
        { "R1a", A.Request(lines: []) },
        { "R1b", A.Request(lines: Enumerable.Range(1, 101).Select(i => A.Line(sku: $"S{i}")).ToList()) },
        { "R1c", A.Request(lines: [A.Line(quantity: 0)]) },
        { "R1c", A.Request(lines: [A.Line(quantity: -3)]) },
        { "R1d", A.Request(lines: [A.Line(quantity: 10_001)]) },
        { "R1e", A.Request(lines: [A.Line(unitPrice: -0.01m)]) },
        { "R1f", A.Request(lines: [A.Line(unitPrice: 1.005m)]) },
        { "R1f", A.Request(lines: [A.Line(unitPrice: 0.001m)]) },
        { "R1g", A.Request(coupon: "TENOF") },
        { "R1g", A.Request(coupon: "SPRING15") },
        { "R1h", A.Request(country: "DEU") },
        { "R1h", A.Request(country: "D") },
        { "R1h", A.Request(country: "") },
        { "R1h", A.Request(country: "D1") },
        { "R1i", A.Request(lines: [A.Line(sku: "")]) },
        { "R1i", A.Request(lines: [A.Line(sku: new string('X', 51))]) },
        { "R1j", A.Request(lines: [A.Line(unitPrice: 1_000_000.01m)]) },
    };

    [Theory]
    [MemberData(nameof(InvalidRequests))]
    public void Invalid_request_is_rejected_with_its_rule(string rule, InvoiceRequest request)
    {
        var ex = Assert.Throws<InvoiceValidationException>(() => A.Calculate(request));
        Assert.Contains(ex.Errors, e => e.Rule == rule);
    }

    public static TheoryData<InvoiceRequest> ValidEdgeRequests => new()
    {
        A.Request(lines: Enumerable.Range(1, 100).Select(i => A.Line(sku: $"S{i}")).ToList()),   // exactly 100 lines
        A.Request(lines: [A.Line(quantity: 1)]),
        A.Request(lines: [A.Line(quantity: 10_000)]),
        A.Request(lines: [A.Line(unitPrice: 0m)]),          // free item
        A.Request(lines: [A.Line(unitPrice: 1.500m)]),      // 1.50 with a trailing zero, as JSON can send it
        A.Request(coupon: " tenoff "),                      // case and spaces ignored
        A.Request(coupon: "spring20"),
        A.Request(coupon: ""),                              // blank means no coupon
        A.Request(coupon: "   "),
        A.Request(country: "de"),
        A.Request(lines: [A.Line(sku: new string('X', 50))]),
        A.Request(lines: [A.Line(unitPrice: 1_000_000.00m, quantity: 10_000)]),
    };

    [Theory]
    [MemberData(nameof(ValidEdgeRequests))]
    public void Edge_values_inside_the_limits_are_accepted(InvoiceRequest request)
    {
        var result = A.Calculate(request);
        Assert.True(result.Total >= 0);
    }

    [Fact]
    public void All_problems_are_reported_together()
    {
        var request = A.Request(lines: [A.Line(quantity: 0), A.Line(unitPrice: -1m)], coupon: "NOPE");
        var ex = Assert.Throws<InvoiceValidationException>(() => A.Calculate(request));
        Assert.Equal(["R1c", "R1e", "R1g"], ex.Errors.Select(e => e.Rule).Order().ToArray());
    }

    [Fact]
    public void Error_message_names_the_line()
    {
        var request = A.Request(lines: [A.Line(), A.Line(quantity: 0, sku: "BAD-SKU")]);
        var ex = Assert.Throws<InvoiceValidationException>(() => A.Calculate(request));
        Assert.Contains("line 2", Assert.Single(ex.Errors).Message);
    }
}
