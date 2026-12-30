using Ecommerce.Application.Products;
using Ecommerce.Domain.Orders;
using FluentValidation;

namespace Ecommerce.Application.Orders.GetOrderQuote;
public class GetOrderQuoteQueryValidator : AbstractValidator<GetOrderQuoteQuery>
{
    public GetOrderQuoteQueryValidator()
    {
        // The coupon code has no rule here: any code that can't be used is a problem in the quote.
        RuleFor(c => c.Market).NotNull();
        RuleFor(c => c.Market).ValidMarket();
        RuleFor(c => c.Items).NotEmpty();
        RuleFor(c => c.Items)
            .Must(items => items is null || items.Count <= OrderQuoteCalculator.MaxItems)
            .WithMessage($"A quote can have at most {OrderQuoteCalculator.MaxItems} items.");
        // Too many items get that one error, not one more for each of them.
        RuleForEach(c => c.Items).NotNull().ChildRules(item =>
        {
            item.RuleFor(i => i.ProductId).NotEmpty();
            item.RuleFor(i => i.Quantity).GreaterThan(0);
        }).When(c => c.Items is null || c.Items.Count <= OrderQuoteCalculator.MaxItems);
    }
}
