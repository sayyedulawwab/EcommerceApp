using Ecommerce.Domain.Products;
using Ecommerce.Domain.Shared;
using Microsoft.Extensions.Options;

namespace Ecommerce.Application.Shop;

public sealed class ShopOptionsValidator : IValidateOptions<ShopOptions>
{
    public ValidateOptionsResult Validate(string? name, ShopOptions options)
    {
        List<string> failures = [];

        foreach (string market in Market.All.Select(market => market.Name))
        {
            string setting = $"{ShopOptions.SectionName}:{nameof(ShopOptions.DeliveryFees)}:{market}";

            if (!options.DeliveryFees.TryGetValue(market, out decimal? fee) || fee is null)
            {
                // Binding leaves out a value that isn't a number, so it ends up here too.
                failures.Add($"{setting} is required, as a number.");
            }
            // A fee is money like a price, so it has to fit the same decimal(18, 2).
            else if (fee is < 0 or > ProductPrices.MaxAmount || decimal.Round(fee.Value, ProductPrices.Scale) != fee)
            {
                failures.Add($"{setting} must be 0 or more, with at most 2 decimal places and 16 digits before them.");
            }
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
