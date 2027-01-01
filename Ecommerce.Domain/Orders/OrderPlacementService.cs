using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Coupons;
using Ecommerce.Domain.Products;
using Ecommerce.Domain.Users;

namespace Ecommerce.Domain.Orders;

// Placing an order changes up to three aggregates: the order is created, each product loses stock,
// and the coupon counts a redemption. None of them owns this rule, so it lives here. The amounts come
// from OrderQuoteCalculator, so an order costs what its quote said.
public static class OrderPlacementService
{
    // products holds those of the asked IDs that exist. coupon is null when none was asked for.
    public static Result<Order> Place(
        UserId userId,
        IReadOnlyList<(ProductId ProductId, int Quantity)> items,
        IReadOnlyDictionary<ProductId, Product> products,
        Coupon? coupon,
        OrderCheckout checkout,
        DateTime utcNow)
    {
        Result request = Check(items, checkout);

        if (request.IsFailure)
        {
            return Result.Failure<Order>(request.Error);
        }

        OrderQuote quote = OrderQuoteCalculator.Calculate(
            items, products, checkout.Market, couponAsked: coupon is not null, coupon, checkout.DeliveryFee, utcNow);

        // Everything is checked before anything changes.
        if (quote.Problems.Count > 0)
        {
            return Result.Failure<Order>(ToError(quote.Problems[0].Code, coupon, utcNow));
        }

        // The amounts are stored as decimal(18, 2).
        if (quote.Subtotal.Amount > ProductPrices.MaxAmount || quote.Total.Amount > ProductPrices.MaxAmount)
        {
            return Result.Failure<Order>(OrderErrors.TotalTooLarge);
        }

        if (quote.Total.Amount != checkout.ExpectedTotal)
        {
            return Result.Failure<Order>(OrderErrors.TotalChanged);
        }

        // The gateway takes no smaller payment, so the order could never be paid.
        if (checkout.PaymentMethod == PaymentMethod.Online && quote.Total.Amount < checkout.OnlineMinimum)
        {
            return Result.Failure<Order>(OrderErrors.BelowOnlineMinimum);
        }

        foreach (OrderQuoteLine line in quote.Lines)
        {
            Result removeStock = line.Product!.RemoveStock(line.Quantity, utcNow);

            if (removeStock.IsFailure)
            {
                return Result.Failure<Order>(removeStock.Error);
            }
        }

        if (coupon is not null)
        {
            Result redeem = coupon.Redeem(utcNow);

            if (redeem.IsFailure)
            {
                return Result.Failure<Order>(redeem.Error);
            }
        }

        return Order.Create(userId, quote, checkout, coupon?.Id, utcNow);
    }

    private static Result Check(IReadOnlyList<(ProductId ProductId, int Quantity)> items, OrderCheckout checkout)
    {
        if (items.Count == 0)
        {
            return Result.Failure(OrderErrors.Empty);
        }

        if (items.Count > OrderQuoteCalculator.MaxItems)
        {
            return Result.Failure(OrderErrors.TooManyItems);
        }

        if (items.Any(item => item.Quantity <= 0))
        {
            return Result.Failure(OrderErrors.InvalidQuantity);
        }

        // Every order with the same empty id would pass for a repeat of the first.
        if (checkout.ClientOrderId == Guid.Empty)
        {
            return Result.Failure(OrderErrors.EmptyClientOrderId);
        }

        return Countries.IsDeliveredTo(checkout.Address.Country, checkout.Market)
            ? Result.Success()
            : Result.Failure(OrderErrors.CountryNotInMarket);
    }

    private static Error ToError(OrderQuoteProblemCode code, Coupon? coupon, DateTime utcNow) => code switch
    {
        OrderQuoteProblemCode.NotFound => ProductErrors.NotFound,
        OrderQuoteProblemCode.NotSoldInMarket => ProductErrors.NotSoldInMarket,
        OrderQuoteProblemCode.InsufficientStock => ProductErrors.InsufficientStock,
        // The coupon's own reason: not active yet, expired or used up.
        OrderQuoteProblemCode.CouponInvalid => coupon!.CanRedeem(utcNow).Error,
        _ => throw new ArgumentOutOfRangeException(nameof(code), code, null),
    };
}
