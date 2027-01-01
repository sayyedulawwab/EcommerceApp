using Ecommerce.Application.Abstractions.Data;
using Ecommerce.Application.Abstractions.Messaging;
using Ecommerce.Application.Abstractions.Payments;
using Ecommerce.Application.Exceptions;
using Ecommerce.Application.Payments;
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
    IOptions<OnlinePaymentOptions> paymentOptions,
    IPaymentGateway gateway,
    ILogger<PlaceOrderCommandHandler> logger)
    : ICommandHandler<PlaceOrderCommand, PlacedOrderResponse>
{
    // A double click or a retry sends the same order again, under the same client order id. It gets the first
    // order back, even if a price, the stock or the coupon has changed since.
    public async Task<Result<PlacedOrderResponse>> HandleAsync(PlaceOrderCommand request, CancellationToken cancellationToken)
    {
        PlacedOrderResponse? first = await FindPlacedAsync(request, cancellationToken);

        if (first is not null)
        {
            return first;
        }

        // The same request can also arrive while this one is being handled. Then this one fails, in one of
        // the ways below, and the order is there to be found.
        Result<PlacedOrderResponse> result;

        try
        {
            result = await PlaceAsync(request, cancellationToken);
        }
        // The other request saved first: the save breaks the unique index, or finds a product or the coupon changed.
        catch (Exception exception) when (exception is UniqueConstraintException or ConcurrencyException)
        {
            first = await FindPlacedAsync(request, cancellationToken);

            if (first is null)
            {
                throw;
            }

            return first;
        }

        // It saved before this one read the stock or the coupon, which may have left too little of either.
        if (result.IsFailure)
        {
            first = await FindPlacedAsync(request, cancellationToken);

            if (first is not null)
            {
                return first;
            }
        }

        return result;
    }

    // Reads the database, not what this request tracks: an order that failed to save is not found.
    private async Task<PlacedOrderResponse?> FindPlacedAsync(PlaceOrderCommand request, CancellationToken cancellationToken)
    {
        OrderId? id = await dbContext.Orders
            .AsNoTracking()
            .Where(order => order.UserId == new UserId(request.UserId) && order.ClientOrderId == request.ClientOrderId)
            .Select(order => order.Id)
            .FirstOrDefaultAsync(cancellationToken);

        return id is null ? null : new PlacedOrderResponse { Id = id.Value, IsRepeat = true };
    }

    private async Task<Result<PlacedOrderResponse>> PlaceAsync(PlaceOrderCommand request, CancellationToken cancellationToken)
    {
        // What can be refused without the database comes first.
        Result<OrderCheckout> checkout = CreateCheckout(request);

        if (checkout.IsFailure)
        {
            return Result.Failure<PlacedOrderResponse>(checkout.Error);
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
                return Result.Failure<PlacedOrderResponse>(couponCode.Error);
            }

            coupon = await dbContext.Coupons.FirstOrDefaultAsync(c => c.Code == couponCode.Value, cancellationToken);

            if (coupon is null)
            {
                return Result.Failure<PlacedOrderResponse>(CouponErrors.NotFound);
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
            return Result.Failure<PlacedOrderResponse>(placeResult.Error);
        }

        Order order = placeResult.Value;

        dbContext.Orders.Add(order);

        await dbContext.SaveChangesAsync(cancellationToken);

        // The product search is cached, and placing an order changed the stock it shows.
        await ProductCache.ClearAsync(cache, logger, cancellationToken);

        return new PlacedOrderResponse { Id = order.Id.Value };
    }

    private Result<OrderCheckout> CreateCheckout(PlaceOrderCommand request)
    {
        Result<Market> market = Market.FromName(request.Market);

        if (market.IsFailure)
        {
            return Result.Failure<OrderCheckout>(market.Error);
        }

        PaymentMethod paymentMethod = Enum.Parse<PaymentMethod>(request.PaymentMethod);

        if (!MarketPaymentMethods.For(market.Value, gateway.IsAvailable).Contains(paymentMethod))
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
            request.ExpectedTotal,
            request.ClientOrderId,
            paymentOptions.Value.MinimumFor(market.Value));
    }
}
