using Ecommerce.Application.Abstractions.Data;
using Ecommerce.Application.Abstractions.Messaging;
using Ecommerce.Application.Shop;
using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Coupons;
using Ecommerce.Domain.Orders;
using Ecommerce.Domain.Products;
using Ecommerce.Domain.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Ecommerce.Application.Orders.GetOrderQuote;
// Not cached: prices, stock and the coupon are read from the database, so the quote is never stale.
internal sealed class GetOrderQuoteQueryHandler(
    IApplicationDbContext dbContext,
    TimeProvider timeProvider,
    IOptions<ShopOptions> shopOptions)
    : IQueryHandler<GetOrderQuoteQuery, OrderQuoteResponse>
{
    public async Task<Result<OrderQuoteResponse>> HandleAsync(GetOrderQuoteQuery request, CancellationToken cancellationToken)
    {
        Result<Market> market = Market.FromName(request.Market);

        if (market.IsFailure)
        {
            return Result.Failure<OrderQuoteResponse>(market.Error);
        }

        var productIds = request.Items.Select(item => new ProductId(item.ProductId)).ToList();

        Dictionary<ProductId, Product> products = await dbContext.Products
            .AsNoTracking()
            .Where(product => productIds.Contains(product.Id))
            .ToDictionaryAsync(product => product.Id, cancellationToken);

        Coupon? coupon = null;

        if (request.CouponCode is not null)
        {
            Result<CouponCode> couponCode = CouponCode.Create(request.CouponCode);

            if (couponCode.IsSuccess)
            {
                coupon = await dbContext.Coupons.AsNoTracking().FirstOrDefaultAsync(c => c.Code == couponCode.Value, cancellationToken);
            }
        }

        OrderQuote quote = OrderQuoteCalculator.Calculate(
            [.. request.Items.Select(item => (new ProductId(item.ProductId), item.Quantity))],
            products,
            market.Value,
            couponAsked: request.CouponCode is not null,
            coupon,
            shopOptions.Value.DeliveryFeeFor(market.Value),
            timeProvider.GetUtcNow().UtcDateTime);

        return new OrderQuoteResponse
        {
            Lines =
            [
                .. quote.Lines.Select(line => new OrderQuoteLineResponse
                {
                    ProductId = line.ProductId.Value,
                    Name = line.Product?.Name.Value,
                    Quantity = line.Quantity,
                    UnitPrice = line.UnitPrice?.Amount,
                    Stock = line.Product?.Quantity,
                    LineTotal = line.LineTotal?.Amount
                })
            ],
            Subtotal = quote.Subtotal.Amount,
            Discount = quote.Discount.Amount,
            DeliveryFee = quote.DeliveryFee.Amount,
            Total = quote.Total.Amount,
            Currency = quote.Total.Currency.Code,
            Problems =
            [
                .. quote.Problems.Select(problem => new OrderQuoteProblemResponse
                {
                    Code = problem.Code.ToString(),
                    ProductId = problem.ProductId?.Value
                })
            ]
        };
    }
}
