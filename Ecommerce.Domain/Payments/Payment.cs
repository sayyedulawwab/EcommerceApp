using System.Security.Cryptography;
using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Orders;
using Ecommerce.Domain.Shared;

namespace Ecommerce.Domain.Payments;

// One attempt to pay an order, or the cash collected for it. An aggregate of its own, because an online order
// can have several attempts.
public sealed class Payment : AggregateRoot<PaymentId>
{
    public const int ReferenceMaxLength = 64;
    // The longest reference the gateway takes.
    public const int ReferenceLength = 30;
    public const int GatewayIdMaxLength = 100;
    public const int NoteMaxLength = 500;

    private Payment(PaymentId id, OrderId orderId, PaymentMethod method, PaymentStatus status, DateTime createdOnUtc) : base(id)
    {
        OrderId = orderId;
        Method = method;
        Status = status;
        CreatedOnUtc = createdOnUtc;
    }

#pragma warning disable CS8618 // Used by EF Core to materialize the entity
    private Payment()
    {
    }
#pragma warning restore CS8618

    public OrderId OrderId { get; private set; }
    public PaymentMethod Method { get; private set; }
    public PaymentStatus Status { get; private set; }
    public Money Amount { get; private set; } = null!;
    public DateTime CreatedOnUtc { get; private set; }

#pragma warning disable S1144 // Only EF Core sets Note until something writes one.
    // Why an admin had to look at it. Null for a payment that never needed one.
    public PaymentAttentionReason? AttentionReason { get; private set; }
    // Our own reference, sent to the gateway. Null for cash.
    public string? Reference { get; private set; }
    // The gateway's id of the payment. Null for cash.
    public string? GatewayId { get; private set; }
    public string? Note { get; private set; }
    public DateTime? UpdatedOnUtc { get; private set; }
#pragma warning restore S1144

    // One attempt to pay an online order. The amount is the order's; the reference is random, because anyone who
    // knows it can make the app ask the gateway about the payment.
    public static Result<Payment> Start(Order order, TimeSpan window, DateTime utcNow)
    {
        if (order.PaymentMethod != PaymentMethod.Online)
        {
            return Result.Failure<Payment>(OrderErrors.NotPayableOnline);
        }

        if (order.PaidOnUtc is not null)
        {
            return Result.Failure<Payment>(OrderErrors.AlreadyPaid);
        }

        if (order.Status != OrderStatus.Placed)
        {
            return Result.Failure<Payment>(OrderErrors.Cancelled);
        }

        if (utcNow > order.CreatedOnUtc + window)
        {
            return Result.Failure<Payment>(OrderErrors.PaymentWindowClosed);
        }

        return new Payment(PaymentId.New(), order.Id, PaymentMethod.Online, PaymentStatus.Pending, utcNow)
        {
            // A copy: EF Core doesn't let two entities own the same instance.
            Amount = order.TotalPrice with { },
            Reference = RandomNumberGenerator.GetHexString(ReferenceLength, lowercase: true),
        };
    }

    // The gateway gave no payment page for this attempt.
    public void Fail(DateTime utcNow)
    {
        Close(PaymentStatus.Failed, utcNow);
    }

    // Nothing was paid: status is Failed or Cancelled. Only a pending attempt changes.
    internal void Close(PaymentStatus status, DateTime utcNow)
    {
        if (Status == PaymentStatus.Pending)
        {
            Status = status;
            UpdatedOnUtc = utcNow;
        }
    }

    // Internal, like CashReceived: a payment only succeeds together with its order.
    internal void Succeed(string? gatewayId, DateTime utcNow)
    {
        Status = PaymentStatus.Succeeded;
        GatewayId = gatewayId;
        UpdatedOnUtc = utcNow;
    }

    internal void Flag(PaymentAttentionReason reason, string? gatewayId, DateTime utcNow)
    {
        Status = PaymentStatus.NeedsAttention;
        AttentionReason = reason;
        GatewayId = gatewayId;
        UpdatedOnUtc = utcNow;
    }

    // Internal so a payment only succeeds through a domain service, which also marks the order paid.
    internal static Payment CashReceived(OrderId orderId, Money amount, DateTime utcNow)
    {
        return new Payment(PaymentId.New(), orderId, PaymentMethod.CashOnDelivery, PaymentStatus.Succeeded, utcNow)
        {
            Amount = amount,
        };
    }
}
