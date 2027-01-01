using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Payments;

namespace Ecommerce.Domain.Orders;

// Delivering a cash order changes two aggregates: the order is delivered and marked paid, and the cash collected
// for it is recorded as a payment. Recording money writes the order's row, which has a concurrency token, so of a
// payment and a cancellation at the same moment only one can be saved.
public static class OrderDeliveryService
{
    // Returns the payment to save, or null when delivering records none.
    public static Result<Payment?> Deliver(Order order, DateTime utcNow)
    {
        bool wasDelivered = order.Status == OrderStatus.Delivered;

        Result delivery = order.Deliver(utcNow);

        if (delivery.IsFailure)
        {
            return Result.Failure<Payment?>(delivery.Error);
        }

        // An online order was paid before it could be packed.
        if (wasDelivered || order.PaymentMethod != PaymentMethod.CashOnDelivery)
        {
            return Result.Success<Payment?>(null);
        }

        order.MarkPaid(utcNow);

        // A copy: EF Core doesn't let two entities own the same instance.
        return Result.Success<Payment?>(Payment.CashReceived(order.Id, order.TotalPrice with { }, utcNow));
    }
}
