namespace Calculations;

/// <summary>The rate tables of rules.md R3, R4 and R5, and the rounding of R7.</summary>
public static class DiscountRules
{
    public const decimal CapShareOfGross = 0.30m;
    public const decimal TenOffAmount = 10.00m;
    public const decimal TenOffMinimum = 30.00m;
    public const decimal Spring20Rate = 0.20m;

    /// <summary>R3: volume discount rate for one line's quantity.</summary>
    public static decimal VolumeRate(int quantity) => throw new NotImplementedException();

    /// <summary>R4: tier discount rate.</summary>
    public static decimal TierRate(CustomerTier tier) => throw new NotImplementedException();

    /// <summary>R7: 2 decimals, midpoint away from zero.</summary>
    public static decimal RoundMoney(decimal amount) => throw new NotImplementedException();
}
