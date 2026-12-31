using Ecommerce.Application.Abstractions.Data;
using Ecommerce.Application.Abstractions.Messaging;
using Ecommerce.Application.Products;
using Ecommerce.Application.Shop;
using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Coupons;
using Ecommerce.Domain.Orders;
using Ecommerce.Domain.Products;
using Ecommerce.Domain.Shared;
using Ecommerce.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ecommerce.Application.Orders.PlaceOrder;
internal sealed class PlaceOrderCommandHandler(
    IApplicationDbContext dbContext,
    TimeProvider timeProvider,
    HybridCache cache,
    IOptions<ShopOptions> shopOptions,
    ILogger<PlaceOrderCommandHandler> logger)
    : ICommandHandler<PlaceOrderCommand, Guid>
{
    public async Task<Result<Guid>> HandleAsync(PlaceOrderCommand request, CancellationToken cancellationToken)
    {
        // What can be refused without the database comes first.
        Result<OrderCheckout> checkout = CreateCheckout(request);

        if (checkout.IsFailure)
        {
            return Result.Failure<Guid>(checkout.Error);
        }

        // Load every product in the order with one query, instead of one query per item.
        var productIds = request.Items.Select(item => new ProductId(item.ProductId)).ToList();

        Dictionary<ProductId, Product> products = await dbContext.Products
            .Where(product => productIds.Contains(product.Id))
            .ToDictionaryAsync(product => product.Id, cancellationToken);

        Coupon? coupon = null;

        if (request.CouponCode is not null)
        {
            Result<CouponCode> couponCode = CouponCode.Create(request.CouponCode);

            if (couponCode.IsFailure)
            {
                return Result.Failure<Guid>(couponCode.Error);
            }

            coupon = await dbContext.Coupons.FirstOrDefaultAsync(c => c.Code == couponCode.Value, cancellationToken);

            if (coupon is null)
            {
                return Result.Failure<Guid>(CouponErrors.NotFound);
            }
        }

        Result<Order> placeResult = OrderPlacementService.Place(
            new UserId(request.UserId),
            [.. request.Items.Select(item => (new ProductId(item.ProductId), item.Quantity))],
            products,
            coupon,
            checkout.Value,
            timeProvider.GetUtcNow().UtcDateTime);

        if (placeResult.IsFailure)
        {
            return Result.Failure<Guid>(placeResult.Error);
        }

        Order order = placeResult.Value;

        dbContext.Orders.Add(order);

        await dbContext.SaveChangesAsync(cancellationToken);

        // The product search is cached, and placing an order changed the stock it shows.
        await ProductCache.ClearAsync(cache, logger, cancellationToken);

        return order.Id.Value;
    }

    private Result<OrderCheckout> CreateCheckout(PlaceOrderCommand request)
    {
        Result<Market> market = Market.FromName(request.Market);

        if (market.IsFailure)
        {
            return Result.Failure<OrderCheckout>(market.Error);
        }

        PaymentMethod paymentMethod = Enum.Parse<PaymentMethod>(request.PaymentMethod);

        if (!MarketPaymentMethods.For(market.Value).Contains(paymentMethod))
        {
            return Result.Failure<OrderCheckout>(OrderErrors.PaymentMethodNotAvailable);
        }

        OrderAddress typed = request.Address;
        Result<Address> address = Address.Create(
            typed.FullName, typed.Phone, typed.Line1, typed.Line2, typed.City, typed.PostalCode, typed.Country);

        if (address.IsFailure)
        {
            return Result.Failure<OrderCheckout>(address.Error);
        }

        return new OrderCheckout(
            market.Value,
            paymentMethod,
            address.Value,
            shopOptions.Value.DeliveryFeeFor(market.Value),
            request.ExpectedTotal);
    }
}
