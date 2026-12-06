using Calculations;

namespace UnitTests;

/// <summary>Short ways to build requests in tests: one line by default, tax-exempt so tax stays out of the way.</summary>
internal static class A
{
    public static InvoiceLine Line(decimal unitPrice = 10.00m, int quantity = 1, string sku = "SKU-1") => new(sku, unitPrice, quantity);

    public static InvoiceRequest Request(
        IReadOnlyList<InvoiceLine>? lines = null,
        CustomerTier tier = CustomerTier.Standard,
        string? coupon = null,
        string country = "DE",
        bool taxExempt = true) =>
        new(lines ?? [Line()], tier, coupon, country, taxExempt);

    public static InvoiceResult Calculate(InvoiceRequest request) => new InvoiceCalculator(new StaticTaxRates()).Calculate(request);
}
