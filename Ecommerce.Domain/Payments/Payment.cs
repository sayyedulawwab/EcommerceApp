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
    // Each attempt is a call to the gateway and a payment to ask about later.
    public const int MaxPerOrder = 5;
    // Not sooner, because the customer's own request can still be waiting for the gateway's page and about to save.
    private static readonly TimeSpan FirstQuestionAfter = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan OftenAskedFor = TimeSpan.FromHours(1);
    private static readonly TimeSpan RarelyAskedEvery = TimeSpan.FromHours(1);
    private static readonly TimeSpan GivenUpAfter = TimeSpan.FromHours(24);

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

    // Why an admin had to look at it. Null for a payment that never needed one.
    public PaymentAttentionReason? AttentionReason { get; private set; }
    // Our own reference, sent to the gateway. Null for cash.
    public string? Reference { get; private set; }
    // The gateway's id of the payment. Null for cash.
    public string? GatewayId { get; private set; }
    // What the admin who closed it wrote. Null for a payment no admin closed.
    public PaymentNote? Note { get; private set; }
    public DateTime? UpdatedOnUtc { get; private set; }
    // When the gateway was last asked about it while it was pending, with or without an answer.
    public DateTime? LastAskedOnUtc { get; private set; }

    // One attempt to pay an online order. The amount is the order's; the reference is random, because anyone who
    // knows it can make the app ask the gateway about the payment. earlierAttempts counts every attempt of the
    // order, also one that got no payment page. Internal: OrderPaymentService also writes the order's row.
    internal static Result<Payment> Start(Order order, int earlierAttempts, TimeSpan window, DateTime utcNow)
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

        if (earlierAttempts >= MaxPerOrder)
        {
            return Result.Failure<Payment>(OrderErrors.TooManyPaymentAttempts);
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

    // Whether to ask the gateway about a pending attempt whose end nobody told us: each time in its first hour, then
    // once an hour until an answer ends it. One that is a day old fails with the next answer, so without one it is
    // still asked about: it may be paid.
    public bool IsDueToBeAsked(DateTime utcNow)
    {
        TimeSpan age = utcNow - CreatedOnUtc;

        return Status == PaymentStatus.Pending
            && age >= FirstQuestionAfter
            && (age < OftenAskedFor || LastAskedOnUtc is null || utcNow - LastAskedOnUtc >= RarelyAskedEvery);
    }

    public void Asked(DateTime utcNow)
    {
        if (Status == PaymentStatus.Pending)
        {
            LastAskedOnUtc = utcNow;
        }
    }

    internal bool IsGivenUp(DateTime utcNow) => utcNow - CreatedOnUtc >= GivenUpAfter;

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

    // An admin gave the money back in the gateway's own panel: there are no refunds through the gateway. The
    // reason stays, so the record still says why.
    public Result MarkRefunded(PaymentNote note, DateTime utcNow)
    {
        if (Status != PaymentStatus.NeedsAttention)
        {
            return Result.Failure(PaymentErrors.NoAttentionNeeded);
        }

        CloseByAdmin(PaymentStatus.Refunded, note, utcNow);

        return Result.Success();
    }

    // Internal, like Succeed: accepting a payment also marks the order paid.
    internal void Accept(PaymentNote note, DateTime utcNow)
    {
        CloseByAdmin(PaymentStatus.Succeeded, note, utcNow);
    }

    private void CloseByAdmin(PaymentStatus status, PaymentNote note, DateTime utcNow)
    {
        Status = status;
        Note = note;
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
