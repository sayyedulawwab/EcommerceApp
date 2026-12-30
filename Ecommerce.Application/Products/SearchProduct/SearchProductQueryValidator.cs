using Ecommerce.Domain.Products;
using FluentValidation;

namespace Ecommerce.Application.Products.SearchProduct;
public class SearchProductQueryValidator : AbstractValidator<SearchProductQuery>
{
    public const int MaxPageSize = 100;

    // The trigram index needs at least one three-letter piece to look up. A shorter keyword scans the whole index,
    // and keyword searches are not cached.
    public const int MinKeywordLength = 3;

    // Each one adds a condition to the query.
    public const int MaxSpecificationFilters = 10;

    // The only columns a product list can be sorted by.
    public static readonly string[] SortColumns = ["Name", "PriceAmount", "CreatedOnUtc"];

    public SearchProductQueryValidator()
    {
        // A page or page size below 1 is not an error: the handler falls back to the defaults.
        RuleFor(q => q.PageSize).LessThanOrEqualTo(MaxPageSize);
        RuleFor(q => q.SortColumn)
            .Must(column => SortColumns.Contains(column))
            .When(q => q.SortColumn is not null)
            .WithMessage("SortColumn must be one of: " + string.Join(", ", SortColumns));
        RuleFor(q => q.Keyword)
            .Must(keyword => keyword!.Trim().Length >= MinKeywordLength)
            .When(q => !string.IsNullOrWhiteSpace(q.Keyword))
            .WithMessage($"Keyword must be at least {MinKeywordLength} characters");
        RuleFor(q => q.Market).ValidMarket();
        RuleFor(q => q.Spec)
            .Cascade(CascadeMode.Stop)
            .Must(spec => spec!.Count <= MaxSpecificationFilters)
            .WithMessage($"At most {MaxSpecificationFilters} specification filters are allowed")
            .Must(spec => spec!.TrueForAll(text => SpecificationFilter.Parse(text).IsSuccess))
            .WithMessage($"Each specification filter is name:value, such as Colour:Red, with a name of at most {ProductSpecification.MaxNameLength} characters and a value of at most {ProductSpecification.MaxValueLength}")
            .When(q => q.Spec is not null);

        // A price only means something in a market, so without one the list can't be filtered or sorted by price.
        When(q => q.Market is null, () =>
        {
            RuleFor(q => q.MinPrice).Null().WithMessage("Choose a market to filter by price");
            RuleFor(q => q.MaxPrice).Null().WithMessage("Choose a market to filter by price");
            RuleFor(q => q.SortColumn).NotEqual("PriceAmount").WithMessage("Choose a market to sort by price");
        });
    }
}
