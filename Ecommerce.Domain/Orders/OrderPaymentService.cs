using Ecommerce.Domain.Payments;

namespace Ecommerce.Domain.Orders;

// What the gateway says about one attempt, applied to the attempt and its order. Deciding twice on the same
// answer changes nothing more. Paying writes the order's row, which has a concurrency token, so of two payments,
// or a payment and a cancellation, at the same moment only one can be saved; the other is decided again.
public static class OrderPaymentService
{
    // The answer can hold several tries under the attempt's one reference, and all of them are decided on.
    public static void Record(Order order, Payment payment, IReadOnlyList<GatewayTransaction> transactions, DateTime utcNow)
    {
        // An admin's matter from here on: a later answer doesn't take it away from them.
        if (payment.Status is PaymentStatus.NeedsAttention or PaymentStatus.Refunded)
        {
            return;
        }

        List<GatewayTransaction> paid = [.. transactions.Where(transaction => transaction.State == GatewayState.Paid)];

        if (paid.Count == 0)
        {
            CloseWhenOver(payment, transactions, utcNow);

            return;
        }

        bool paidTwice = paid.Select(transaction => transaction.GatewayId).Distinct().Count() > 1;

        // Recorded before. Only a second payment under the same reference is news.
        if (payment.Status == PaymentStatus.Succeeded)
        {
            if (paidTwice)
            {
                payment.Flag(PaymentAttentionReason.DuplicatePayment, payment.GatewayId, utcNow);
            }

            return;
        }

        // A failed or cancelled attempt can still be paid, so it gets here like a pending one.
        List<GatewayTransaction> matching = [.. paid.Where(transaction => Matches(transaction, payment))];
        GatewayTransaction? clean = matching.Find(transaction => !transaction.IsRisky);
        string? gatewayId = (clean ?? matching.FirstOrDefault() ?? paid[0]).GatewayId;

        if (matching.Count == 0)
        {
            payment.Flag(PaymentAttentionReason.AmountMismatch, gatewayId, utcNow);
        }
        else if (order.Status == OrderStatus.Cancelled)
        {
            payment.Flag(PaymentAttentionReason.LatePayment, gatewayId, utcNow);
        }
        else if (order.PaidOnUtc is not null)
        {
            payment.Flag(PaymentAttentionReason.DuplicatePayment, gatewayId, utcNow);
        }
        else if (paidTwice)
        {
            payment.Flag(PaymentAttentionReason.DuplicatePayment, gatewayId, utcNow);

            // One of the two pays the order, if it is a sound one.
            if (clean is not null)
            {
                order.MarkPaid(utcNow);
            }
        }
        else if (clean is null)
        {
            payment.Flag(PaymentAttentionReason.RiskHold, gatewayId, utcNow);
        }
        else
        {
            payment.Succeed(gatewayId, utcNow);
            order.MarkPaid(utcNow);
        }
    }

    // Failed or cancelled counts only when nothing under the reference is still open. No entry at all says
    // nothing: the customer may not have reached the gateway yet.
    private static void CloseWhenOver(Payment payment, IReadOnlyList<GatewayTransaction> transactions, DateTime utcNow)
    {
        if (transactions.Count == 0 || transactions.Any(transaction => transaction.State == GatewayState.Open))
        {
            return;
        }

        bool failed = transactions.Any(transaction => transaction.State == GatewayState.Failed);

        payment.Close(failed ? PaymentStatus.Failed : PaymentStatus.Cancelled, utcNow);
    }

    private static bool Matches(GatewayTransaction transaction, Payment payment)
    {
        return transaction.Amount == payment.Amount.Amount
            && string.Equals(transaction.Currency, payment.Amount.Currency.Code, StringComparison.Ordinal);
    }
}
