using Ecommerce.Domain.Orders;
using FluentValidation;

namespace Ecommerce.Application.Orders;

// The rule for an order status filter, shared by the two order lists so they can't differ.
// It allows null: no filter. Only a name is a status: Enum.TryParse would also read "6", and "Placed,Packed" as the
// sum of the two numbers, which is another status.
internal static class OrderStatusRules
{
    public static void ValidOrderStatus<T>(this IRuleBuilderInitial<T, string?> rule)
    {
        rule.Must(status => status is null || Enum.GetNames<OrderStatus>().Contains(status, StringComparer.OrdinalIgnoreCase))
            .WithMessage("Status must be one of: " + string.Join(", ", Enum.GetNames<OrderStatus>()));
    }
}
