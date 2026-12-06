namespace Calculations;

/// <summary>Calculates an invoice by the rules in docs/rules.md. Pure: no I/O apart from the tax-rate provider.</summary>
public sealed class InvoiceCalculator(ITaxRateProvider taxRates)
{
    public const int MaxLines = 100;
    public const int MaxQuantity = 10_000;
    public static readonly IReadOnlySet<string> KnownCoupons = new HashSet<string>(StringComparer.Ordinal) { "TENOFF", "SPRING20" };

    /// <summary>Returns the invoice, or throws <see cref="InvoiceValidationException"/> listing every problem.</summary>
    public InvoiceResult Calculate(InvoiceRequest request) => throw new NotImplementedException();
}
