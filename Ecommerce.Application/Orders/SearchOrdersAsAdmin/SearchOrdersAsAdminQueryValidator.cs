using Ecommerce.Application.Orders.SearchOrders;
using FluentValidation;

namespace Ecommerce.Application.Orders.SearchOrdersAsAdmin;
public class SearchOrdersAsAdminQueryValidator : AbstractValidator<SearchOrdersAsAdminQuery>
{
    public SearchOrdersAsAdminQueryValidator()
    {
        RuleFor(q => q.Page).InclusiveBetween(1, SearchOrdersQueryValidator.MaxPage);
        RuleFor(q => q.PageSize).InclusiveBetween(1, SearchOrdersQueryValidator.MaxPageSize);
        RuleFor(q => q.Status).ValidOrderStatus();
    }
}
