using Ecommerce.Domain.Shared;
using FluentValidation;

namespace Ecommerce.Application.Products;

// The rule for a market's name, shared by the product reads and the order quote so they can't differ.
// It allows null: where the market is required, add NotNull.
internal static class ProductMarketRules
{
    public static void ValidMarket<T>(this IRuleBuilderInitial<T, string?> rule)
    {
        rule.Must(name => name is null || Market.FromName(name).IsSuccess)
            .WithMessage("Market must be one of: " + string.Join(", ", Market.All.Select(market => market.Name)));
    }
}
