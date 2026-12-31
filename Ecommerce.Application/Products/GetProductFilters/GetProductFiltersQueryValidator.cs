using FluentValidation;

namespace Ecommerce.Application.Products.GetProductFilters;

public class GetProductFiltersQueryValidator : AbstractValidator<GetProductFiltersQuery>
{
    public GetProductFiltersQueryValidator()
    {
        RuleFor(q => q.CategoryId).NotNull();
        RuleFor(q => q.Market).ValidMarket();
    }
}
