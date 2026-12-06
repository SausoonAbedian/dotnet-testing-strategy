namespace Calculations;

/// <summary>Calculates an invoice by the rules in docs/rules.md. Pure: no I/O apart from the tax-rate provider.</summary>
public sealed class InvoiceCalculator(ITaxRateProvider taxRates)
{
    public const int MaxLines = 100;
    public const int MaxQuantity = 10_000;
    public const int MaxSkuLength = 50;
    public const decimal MaxUnitPrice = 1_000_000.00m;
    public static readonly IReadOnlySet<string> KnownCoupons = new HashSet<string>(StringComparer.Ordinal) { "TENOFF", "SPRING20" };

    /// <summary>Returns the invoice, or throws <see cref="InvoiceValidationException"/> listing every problem.</summary>
    public InvoiceResult Calculate(InvoiceRequest request)
    {
        var coupon = NormalizeCoupon(request.CouponCode);
        var errors = Validate(request, coupon);
        if (errors.Count > 0) throw new InvoiceValidationException(errors);

        // R2: exact (whole cents x whole quantities); RoundMoney only fixes the scale at 2 (bug 01).
        var gross = DiscountRules.RoundMoney(request.Lines.Sum(l => l.UnitPrice * l.Quantity));

        // R3, R4, R5 in order, unrounded until the end (R7).
        var volume = request.Lines.Sum(l => l.UnitPrice * l.Quantity * DiscountRules.VolumeRate(l.Quantity));
        var tier = (gross - volume) * DiscountRules.TierRate(request.Tier);
        var left = gross - volume - tier;
        var (couponDiscount, minimumNotMet) = coupon switch
        {
            "TENOFF" when left >= DiscountRules.TenOffMinimum => (DiscountRules.TenOffAmount, false),
            "TENOFF" => (0m, true),
            "SPRING20" => (left * DiscountRules.Spring20Rate, false),
            _ => (0m, false),
        };

        // R6 cap, then R7 rounding once.
        var discount = volume + tier + couponDiscount;
        var cap = gross * DiscountRules.CapShareOfGross;
        var capped = discount > cap;
        if (capped) discount = cap;
        discount = DiscountRules.RoundMoney(discount);
        var net = gross - discount;

        // R8
        decimal rate = 0m;
        if (!request.TaxExempt)
        {
            rate = taxRates.GetRate(request.Country)
                   ?? throw new InvoiceValidationException([new InvoiceError("R8c", $"no tax rate for country '{request.Country}'")]);
        }
        rate = DiscountRules.NormalizeRate(rate);
        var tax = DiscountRules.RoundMoney(net * rate);

        return new InvoiceResult(gross, discount, capped, minimumNotMet, net, rate, tax, net + tax);
    }

    /// <summary>R1g: case and surrounding spaces are ignored; blank means no coupon.</summary>
    private static string? NormalizeCoupon(string? code) =>
        string.IsNullOrWhiteSpace(code) ? null : code.Trim().ToUpperInvariant();

    private static List<InvoiceError> Validate(InvoiceRequest request, string? coupon)
    {
        var errors = new List<InvoiceError>();
        if (request.Lines.Count == 0) errors.Add(new("R1a", "an invoice needs at least one line"));
        if (request.Lines.Count > MaxLines) errors.Add(new("R1b", $"at most {MaxLines} lines, got {request.Lines.Count}"));

        for (var i = 0; i < request.Lines.Count; i++)
        {
            var line = request.Lines[i];
            var where = $"line {i + 1} ({line.Sku})";
            if (line.Quantity < 1) errors.Add(new("R1c", $"{where}: quantity {line.Quantity} must be at least 1"));
            if (line.Quantity > MaxQuantity) errors.Add(new("R1d", $"{where}: quantity {line.Quantity} is above {MaxQuantity}"));
            if (string.IsNullOrEmpty(line.Sku) || line.Sku.Length > MaxSkuLength)
                errors.Add(new("R1i", $"line {i + 1}: SKU must be 1 to {MaxSkuLength} characters"));
            if (line.UnitPrice > MaxUnitPrice) errors.Add(new("R1j", $"{where}: unit price {line.UnitPrice} is above {MaxUnitPrice}"));
            if (line.UnitPrice < 0) errors.Add(new("R1e", $"{where}: unit price {line.UnitPrice} is negative"));
            if (line.UnitPrice * 100 != decimal.Truncate(line.UnitPrice * 100))
                errors.Add(new("R1f", $"{where}: unit price {line.UnitPrice} is not a whole number of cents"));
        }

        if (request.Country is not { Length: 2 } || !request.Country.All(char.IsAsciiLetter))
            errors.Add(new("R1h", $"country '{request.Country}' must be a two-letter code"));
        if (coupon is not null && !KnownCoupons.Contains(coupon))
            errors.Add(new("R1g", $"unknown coupon code '{request.CouponCode}'"));
        return errors;
    }
}
