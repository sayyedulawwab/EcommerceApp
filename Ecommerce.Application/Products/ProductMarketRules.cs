using Ecommerce.Domain.Shared;
using FluentValidation;

namespace Ecommerce.Application.Products;

// The rule for the optional market of a product read, shared so the reads can't differ.
internal static class ProductMarketRules
{
    public static void ValidMarket<T>(this IRuleBuilderInitial<T, string?> rule)
    {
        rule.Must(name => name is null || Market.FromName(name).IsSuccess)
            .WithMessage("Market must be one of: " + string.Join(", ", Market.All.Select(market => market.Name)));
    }
}
