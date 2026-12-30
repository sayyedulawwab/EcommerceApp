using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Shared;

namespace Ecommerce.Domain.Products;

// A separate price for each market: BDT for Bangladesh, USD for abroad. At least one is set.
public record ProductPrices
{
    // The column type the prices are stored in, decimal(18, 2), and the largest amount it holds.
    public const int Precision = 18;
    public const int Scale = 2;
    public const decimal MaxAmount = 9_999_999_999_999_999.99m;

    private ProductPrices(decimal? bdt, decimal? usd)
    {
        Bdt = bdt;
        Usd = usd;
    }

    public decimal? Bdt { get; }
    public decimal? Usd { get; }

    public static Result<ProductPrices> Create(decimal? bdt, decimal? usd)
    {
        if (bdt is null && usd is null)
        {
            return Result.Failure<ProductPrices>(ProductErrors.PriceRequired);
        }

        if (!IsValidAmount(bdt) || !IsValidAmount(usd))
        {
            return Result.Failure<ProductPrices>(ProductErrors.InvalidPrice);
        }

        return new ProductPrices(bdt, usd);
    }

    // The one price used where there is room for only one, until orders know their market:
    // BDT if there is one, otherwise USD.
    public Money PreferredPrice() => Bdt is { } bdt
        ? new Money(bdt, Currency.Bdt)
        : new Money(Usd.GetValueOrDefault(), Currency.Usd);

    // Null when the product has no price in that market's currency, so it isn't sold there.
    public Money? PriceIn(Market market)
    {
        decimal? amount = market.Currency == Currency.Bdt ? Bdt : Usd;

        return amount is { } value ? new Money(value, market.Currency) : null;
    }

    // A missing price is fine here: Create checks that at least one is set.
    private static bool IsValidAmount(decimal? amount) =>
        amount is not { } value || (value is > 0 and <= MaxAmount && decimal.Round(value, Scale) == value);
}
