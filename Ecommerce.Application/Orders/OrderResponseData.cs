using Ecommerce.Application.Abstractions.Data;
using Ecommerce.Domain.Orders;
using Ecommerce.Domain.Payments;
using Microsoft.EntityFrameworkCore;

namespace Ecommerce.Application.Orders;

// The one place orders are read into an OrderResponse, so the lists and the single order can't drift apart.
internal static class OrderResponseData
{
    // The caller filters, sorts and pages. However many orders there are, this runs two queries:
    // one for the orders with their items and products, and one for their payments.
    // forAdmin adds what only an admin sees of a payment.
    public static async Task<List<OrderResponse>> LoadAsync(
        IApplicationDbContext dbContext,
        IQueryable<Order> query,
        bool forAdmin,
        CancellationToken cancellationToken)
    {
        List<Order> orders = await query
            .AsNoTracking()
            .Include(order => order.OrderItems)
            .ThenInclude(orderItem => orderItem.Product)
            .ToListAsync(cancellationToken);

        var orderIds = orders.Select(order => order.Id).ToList();

        ILookup<OrderId, Payment> payments = (await dbContext.Payments
                .AsNoTracking()
                .Where(payment => orderIds.Contains(payment.OrderId))
                .OrderBy(payment => payment.CreatedOnUtc)
                .ThenBy(payment => payment.Id)
                .ToListAsync(cancellationToken))
            .ToLookup(payment => payment.OrderId);

        return orders.Select(order => new OrderResponse
        {
            Id = order.Id.Value,
            UserId = order.UserId.Value,
            OrderItems = order.OrderItems.Select(oi => new OrderItemResponse
            {
                OrderId = oi.OrderId.Value,
                ProductId = oi.ProductId.Value,
                Name = oi.Product.Name.Value,
                Description = oi.Product.Description.Value,
                PriceAmount = oi.UnitPrice.Amount,
                PriceCurrency = oi.UnitPrice.Currency.Code,
                CategoryId = oi.Product.CategoryId.Value,
                Quantity = oi.Quantity,
                CreatedOnUtc = oi.CreatedOnUtc
            }).ToList(),
            TotalPriceAmount = order.TotalPrice.Amount,
            TotalPriceCurrency = order.TotalPrice.Currency.Code,
            DiscountAmount = order.Discount.Amount,
            Market = order.PlacedIn.Name,
            PaymentMethod = order.PaymentMethod.ToString(),
            DeliveryFee = order.DeliveryFee,
            Address = order.ShippingAddress is not { } address ? null : new OrderAddressResponse
            {
                FullName = address.FullName,
                Phone = address.Phone,
                Line1 = address.Line1,
                Line2 = address.Line2,
                City = address.City,
                PostalCode = address.PostalCode,
                Country = address.Country
            },
            Status = order.Status.ToString(),
            CreatedOnUtc = order.CreatedOnUtc,
            PaidOnUtc = order.PaidOnUtc,
            PackedOnUtc = order.PackedOnUtc,
            ShippedOnUtc = order.ShippedOnUtc,
            DeliveredOnUtc = order.DeliveredOnUtc,
            CancelledOnUtc = order.CancelledOnUtc,
            Payments = payments[order.Id].Select(payment => new OrderPaymentResponse
            {
                Id = payment.Id.Value,
                Status = payment.Status.ToString(),
                Reason = forAdmin ? payment.AttentionReason?.ToString() : null,
                GatewayId = forAdmin ? payment.GatewayId : null,
                Note = forAdmin ? payment.Note?.Value : null,
                Amount = payment.Amount.Amount,
                Currency = payment.Amount.Currency.Code,
                CreatedOnUtc = payment.CreatedOnUtc
            }).ToList()
        }).ToList();
    }
}
