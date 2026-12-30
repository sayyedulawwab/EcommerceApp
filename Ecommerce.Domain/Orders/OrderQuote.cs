using Ecommerce.Domain.Shared;

namespace Ecommerce.Domain.Orders;

// What a set of products costs in one market. A line with a problem is listed but not counted:
// Subtotal holds the other lines, and Total is Subtotal - Discount + DeliveryFee.
public sealed record OrderQuote(
    IReadOnlyList<OrderQuoteLine> Lines,
    Money Subtotal,
    Money Discount,
    Money DeliveryFee,
    Money Total,
    IReadOnlyList<OrderQuoteProblem> Problems);
