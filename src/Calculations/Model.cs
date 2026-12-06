namespace Calculations;

public enum CustomerTier { Standard, Silver, Gold }

public sealed record InvoiceLine(string Sku, decimal UnitPrice, int Quantity);

public sealed record InvoiceRequest(
    IReadOnlyList<InvoiceLine> Lines,
    CustomerTier Tier,
    string? CouponCode,
    string Country,
    bool TaxExempt);

/// <summary>Every money value is rounded to 2 decimals, so it fits decimal(18,2) unchanged (rules.md, Output).</summary>
public sealed record InvoiceResult(
    decimal Gross,
    decimal Discount,
    bool DiscountCapped,
    bool CouponMinimumNotMet,
    decimal Net,
    decimal TaxRate,
    decimal Tax,
    decimal Total);

/// <summary>One validation problem; Rule is the rules.md id, for example "R1c".</summary>
public sealed record InvoiceError(string Rule, string Message);

public sealed class InvoiceValidationException(IReadOnlyList<InvoiceError> errors)
    : Exception($"Invoice request is invalid: {string.Join("; ", errors.Select(e => $"{e.Rule} {e.Message}"))}")
{
    public IReadOnlyList<InvoiceError> Errors { get; } = errors;
}
