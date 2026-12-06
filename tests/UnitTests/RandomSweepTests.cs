using Calculations;
using Xunit;
using Xunit.Abstractions;

namespace UnitTests;

/// <summary>
/// Seeded random sweep: thousands of valid random invoices, checking properties that must hold for every one.
/// The seed is fixed and printed, so a failure can be replayed exactly. Set SWEEP_SEED to try another seed.
/// No FsCheck: a plain loop is enough here and shows what property-style testing does.
/// </summary>
public class RandomSweepTests(ITestOutputHelper output)
{
    private const int DefaultSeed = 20261207;
    private const int Invoices = 5_000;
    private static readonly string[] Coupons = ["", "TENOFF", "SPRING20", " tenoff "];
    private static readonly string[] Countries = ["AZ", "DE", "FR", "GB"];

    [Fact]
    public void Properties_hold_for_random_valid_invoices()
    {
        var seed = int.TryParse(Environment.GetEnvironmentVariable("SWEEP_SEED"), out var s) ? s : DefaultSeed;
        output.WriteLine($"Random sweep seed: {seed} ({Invoices} invoices). Replay with SWEEP_SEED={seed}.");
        var random = new Random(seed);
        var calculator = new InvoiceCalculator(new StaticTaxRates());
        var capped = 0;

        for (var i = 0; i < Invoices; i++)
        {
            var request = RandomRequest(random);
            var r = calculator.Calculate(request);
            var context = $"seed {seed}, invoice {i}: {Describe(request)} -> {r}";

            Assert.True(r.Total >= 0 && r.Net >= 0, $"negative amount; {context}");
            Assert.True(r.Discount >= 0, $"negative discount; {context}");
            Assert.True(r.Discount <= DiscountRules.RoundMoney(r.Gross * DiscountRules.CapShareOfGross), $"discount above the cap; {context}");
            Assert.Equal(r.Gross, request.Lines.Sum(l => l.UnitPrice * l.Quantity));
            Assert.Equal(r.Net, r.Gross - r.Discount);
            Assert.Equal(r.Total, r.Net + r.Tax);
            foreach (var amount in new[] { r.Gross, r.Discount, r.Net, r.Tax, r.Total })
                Assert.True(amount == decimal.Round(amount, 2), $"more than 2 decimals ({amount}); {context}");
            if (request.TaxExempt) Assert.Equal(0m, r.Tax);
            if (r.CouponMinimumNotMet) Assert.Equal("TENOFF", request.CouponCode!.Trim().ToUpperInvariant());
            if (r.DiscountCapped) capped++;
        }

        output.WriteLine($"All properties held. {capped} of {Invoices} invoices hit the discount cap.");
        Assert.True(capped > 0, "the sweep never reached the cap, so it did not test it");
    }

    private static InvoiceRequest RandomRequest(Random random)
    {
        var lines = Enumerable.Range(0, random.Next(1, 8))
            .Select(i => new InvoiceLine($"S{i}", random.Next(0, 50_000) / 100m, QuantityFor(random)))
            .ToList();
        return new InvoiceRequest(lines, (CustomerTier)random.Next(3), Coupons[random.Next(Coupons.Length)],
            Countries[random.Next(Countries.Length)], random.Next(5) == 0);
    }

    // Weighted toward the volume boundaries, where mistakes hide.
    private static int QuantityFor(Random random) => random.Next(4) switch
    {
        0 => random.Next(1, 10),
        1 => random.Next(9, 12),
        2 => new[] { 49, 50, 51, 99, 100, 101 }[random.Next(6)],
        _ => random.Next(1, 10_001),
    };

    private static string Describe(InvoiceRequest r) =>
        $"{r.Tier} coupon '{r.CouponCode}' {r.Country} exempt={r.TaxExempt} lines=[{string.Join(", ", r.Lines.Select(l => $"{l.UnitPrice}x{l.Quantity}"))}]";
}
