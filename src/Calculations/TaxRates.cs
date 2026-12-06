namespace Calculations;

/// <summary>The one seam the calculator has to the outside world: where tax rates come from.</summary>
public interface ITaxRateProvider
{
    /// <summary>The rate as a fraction (0.19 for 19%), or null if the country is unknown.</summary>
    decimal? GetRate(string country);
}

/// <summary>A fixed table, enough for this sample. A real service would read rates from configuration or a service.</summary>
public sealed class StaticTaxRates : ITaxRateProvider
{
    private static readonly Dictionary<string, decimal> Rates = new(StringComparer.OrdinalIgnoreCase)
    {
        ["AZ"] = 0.18m,
        ["DE"] = 0.19m,
        ["FR"] = 0.20m,
        ["GB"] = 0.20m,
    };

    public decimal? GetRate(string country) => Rates.TryGetValue(country, out var rate) ? rate : null;
}
