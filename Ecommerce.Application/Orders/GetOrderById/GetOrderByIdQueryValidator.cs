using FluentValidation;

namespace Ecommerce.Application.Orders.GetOrderById;
public class GetOrderByIdQueryValidator : AbstractValidator<GetOrderByIdQuery>
{
    public GetOrderByIdQueryValidator()
    {
        RuleFor(q => q.UserId).NotEmpty();
        RuleFor(q => q.OrderId).NotEmpty().OverridePropertyName("Id");
    }
}
