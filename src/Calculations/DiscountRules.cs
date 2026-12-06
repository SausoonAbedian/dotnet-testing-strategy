namespace Calculations;

/// <summary>The rate tables of rules.md R3, R4 and R5, and the rounding of R7.</summary>
public static class DiscountRules
{
    public const decimal CapShareOfGross = 0.30m;
    public const decimal TenOffAmount = 10.00m;
    public const decimal TenOffMinimum = 30.00m;
    public const decimal Spring20Rate = 0.20m;

    /// <summary>R3: volume discount rate for one line's quantity.</summary>
    public static decimal VolumeRate(int quantity) => quantity switch
    {
        >= 100 => 0.10m,
        >= 50 => 0.05m,
        >= 10 => 0.02m,
        _ => 0m,
    };

    /// <summary>R4: tier discount rate.</summary>
    public static decimal TierRate(CustomerTier tier) => tier switch
    {
        CustomerTier.Gold => 0.05m,
        CustomerTier.Silver => 0.03m,
        _ => 0m,
    };

    /// <summary>
    /// R7: 2 decimals, midpoint away from zero. The result always has a scale of exactly 2 (3 becomes 3.00, not 3),
    /// the same as a decimal(18,2) column returns it (bug 01 in docs/bugs-found.md).
    /// </summary>
    public static decimal RoundMoney(decimal amount) => Math.Round(amount, 2, MidpointRounding.AwayFromZero) + 0.00m;

    /// <summary>A tax rate with a scale of exactly 4, the same as the decimal(5,4) column (bug 01).</summary>
    public static decimal NormalizeRate(decimal rate) => Math.Round(rate, 4, MidpointRounding.AwayFromZero) + 0.0000m;
}
