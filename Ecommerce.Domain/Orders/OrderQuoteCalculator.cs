using Ecommerce.Domain.Coupons;
using Ecommerce.Domain.Products;
using Ecommerce.Domain.Shared;

namespace Ecommerce.Domain.Orders;

// Meant as the one place that adds up what an order costs. OrderPlacementService doesn't use it yet.
// It only reads: no stock is taken and no coupon use is counted.
public static class OrderQuoteCalculator
{
    // Far above a real cart. It bounds the work of one request.
    public const int MaxItems = 100;

    // products holds those of the asked IDs that exist. coupon is null when none was asked for, or when
    // there is none with that code: couponAsked tells the two apart.
    public static OrderQuote Calculate(
        IReadOnlyList<(ProductId ProductId, int Quantity)> items,
        IReadOnlyDictionary<ProductId, Product> products,
        Market market,
        bool couponAsked,
        Coupon? coupon,
        decimal deliveryFee,
        DateTime utcNow)
    {
        List<OrderQuoteLine> lines = [];
        List<OrderQuoteProblem> problems = [];
        decimal subtotal = 0;
        bool anyCounted = false;

        // GroupBy keeps the order in which each product was first asked for.
        foreach (IGrouping<ProductId, (ProductId ProductId, int Quantity)> group in items.GroupBy(item => item.ProductId))
        {
            (OrderQuoteLine line, OrderQuoteProblemCode? problem) = CreateLine(group.Key, Sum(group), products.GetValueOrDefault(group.Key), market);

            lines.Add(line);

            if (problem is { } code)
            {
                problems.Add(new OrderQuoteProblem(code, line.ProductId));
            }
            else
            {
                subtotal += line.LineTotal!.Amount;
                anyCounted = true;
            }
        }

        var subtotalMoney = new Money(subtotal, market.Currency);
        var discount = Money.Zero(market.Currency);

        if (couponAsked)
        {
            if (coupon is not null && coupon.CanRedeem(utcNow).IsSuccess)
            {
                discount = coupon.CalculateDiscount(subtotalMoney);
            }
            else
            {
                problems.Add(new OrderQuoteProblem(OrderQuoteProblemCode.CouponInvalid, null));
            }
        }

        // With nothing to deliver there is no fee.
        var fee = new Money(anyCounted ? deliveryFee : 0, market.Currency);
        var total = new Money(subtotal - discount.Amount + fee.Amount, market.Currency);

        return new OrderQuote(lines, subtotalMoney, discount, fee, total, problems);
    }

    // Added up as long, so many large quantities of one product can't overflow. A sum beyond int is more
    // than any stock, so capping it leaves the line short of stock.
    private static long Sum(IEnumerable<(ProductId ProductId, int Quantity)> items)
    {
        long sum = 0;

        foreach ((_, int quantity) in items)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);
            sum += quantity;
        }

        return sum;
    }

    private static (OrderQuoteLine Line, OrderQuoteProblemCode? Problem) CreateLine(ProductId productId, long sum, Product? product, Market market)
    {
        int quantity = (int)Math.Min(sum, int.MaxValue);

        if (product is null)
        {
            return (new OrderQuoteLine(productId, null, quantity, null, null), OrderQuoteProblemCode.NotFound);
        }

        if (product.Prices?.PriceIn(market) is not { } unitPrice)
        {
            return (new OrderQuoteLine(productId, product, quantity, null, null), OrderQuoteProblemCode.NotSoldInMarket);
        }

        var line = new OrderQuoteLine(productId, product, quantity, unitPrice, new Money(unitPrice.Amount * quantity, unitPrice.Currency));

        return (line, sum > product.Quantity ? OrderQuoteProblemCode.InsufficientStock : null);
    }
}
