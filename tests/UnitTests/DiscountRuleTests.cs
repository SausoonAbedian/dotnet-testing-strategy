using Calculations;
using Xunit;

namespace UnitTests;

/// <summary>rules.md R3 (volume), R4 (tier) and R7 (rounding) as rate tables, boundaries on both sides.</summary>
public class DiscountRuleTests
{
    [Theory]
    [InlineData(1, 0.00)]       // R3d
    [InlineData(9, 0.00)]
    [InlineData(10, 0.02)]      // R3c, lower boundary
    [InlineData(49, 0.02)]
    [InlineData(50, 0.05)]      // R3b
    [InlineData(99, 0.05)]
    [InlineData(100, 0.10)]     // R3a
    [InlineData(10_000, 0.10)]
    public void Volume_rate_by_quantity(int quantity, double expected) =>
        Assert.Equal((decimal)expected, DiscountRules.VolumeRate(quantity));

    [Theory]
    [InlineData(CustomerTier.Gold, 0.05)]       // R4a
    [InlineData(CustomerTier.Silver, 0.03)]     // R4b
    [InlineData(CustomerTier.Standard, 0.00)]   // R4c
    public void Tier_rate(CustomerTier tier, double expected) =>
        Assert.Equal((decimal)expected, DiscountRules.TierRate(tier));

    [Theory]
    [InlineData("2.345", "2.35")]     // midpoint goes away from zero, not to even
    [InlineData("2.335", "2.34")]
    [InlineData("0.045", "0.05")]     // banker's rounding would give 0.04
    [InlineData("2.344", "2.34")]
    [InlineData("19.005", "19.01")]
    [InlineData("1.999", "2.00")]
    [InlineData("3", "3.00")]
    public void Money_rounds_to_cents_midpoint_away_from_zero(string amount, string expected) =>
        Assert.Equal(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture),
            DiscountRules.RoundMoney(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture)));
}
