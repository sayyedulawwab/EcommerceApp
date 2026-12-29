using Ecommerce.Domain.Coupons;
using FluentValidation;

namespace Ecommerce.Application.Orders.PlaceOrder;
public class PlaceOrderCommandValidator : AbstractValidator<PlaceOrderCommand>
{
    public PlaceOrderCommandValidator()
    {
        // The client sends the list as orderItems, so its errors carry that name.
        const string itemsField = "OrderItems";

        RuleFor(c => c.UserId).NotEmpty();
        RuleFor(c => c.OrderStockItems).NotEmpty().OverridePropertyName(itemsField);
        RuleFor(c => c.CouponCode).MaximumLength(CouponCode.MaxLength);
        RuleForEach(c => c.OrderStockItems).NotNull().ChildRules(item =>
        {
            item.RuleFor(i => i.ProductId).NotEmpty();
            item.RuleFor(i => i.Quantity).GreaterThan(0);
        }).OverridePropertyName(itemsField);
    }
}
