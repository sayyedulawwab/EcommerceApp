using Ecommerce.Application.Products;
using Ecommerce.Domain.Coupons;
using Ecommerce.Domain.Orders;
using Ecommerce.Domain.Shared;
using FluentValidation;

namespace Ecommerce.Application.Orders.PlaceOrder;
public class PlaceOrderCommandValidator : AbstractValidator<PlaceOrderCommand>
{
    public PlaceOrderCommandValidator()
    {
        RuleFor(c => c.UserId).NotEmpty();
        RuleFor(c => c.ClientOrderId).NotEmpty();
        RuleFor(c => c.Market).NotNull();
        RuleFor(c => c.Market).ValidMarket();
        // Exact names, the ones GET /api/v1/shop/settings lists. Enum.TryParse would also take numbers.
        RuleFor(c => c.PaymentMethod)
            .Must(name => Enum.GetNames<PaymentMethod>().Contains(name))
            .WithMessage("Payment method must be one of: " + string.Join(", ", Enum.GetNames<PaymentMethod>()));
        RuleFor(c => c.ExpectedTotal).GreaterThanOrEqualTo(0);
        RuleFor(c => c.CouponCode).MaximumLength(CouponCode.MaxLength);

        RuleFor(c => c.Items).NotEmpty();
        RuleFor(c => c.Items)
            .Must(items => items is null || items.Count <= OrderQuoteCalculator.MaxItems)
            .WithMessage(OrderErrors.TooManyItems.Description);
        // Too many items get that one error, not one more for each of them.
        RuleForEach(c => c.Items).NotNull().ChildRules(item =>
        {
            item.RuleFor(i => i.ProductId).NotEmpty();
            item.RuleFor(i => i.Quantity).GreaterThan(0);
        }).When(c => c.Items is null || c.Items.Count <= OrderQuoteCalculator.MaxItems);

        RuleFor(c => c.Address).NotNull();
        RuleFor(c => c.Address).SetValidator(new OrderAddressValidator());

        // Checked only when the market and the country are each valid, so each mistake is reported once.
        RuleFor(c => c.Address.Country)
            .Must((command, country) => Countries.IsDeliveredTo(country, Market.FromName(command.Market).Value))
            .WithMessage(OrderErrors.CountryNotInMarket.Description)
            .When(c => c.Address is not null && Countries.IsKnown(c.Address.Country) && Market.FromName(c.Market).IsSuccess);
    }
}
