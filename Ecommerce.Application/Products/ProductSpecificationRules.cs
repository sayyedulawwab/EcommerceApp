using Ecommerce.Domain.Products;
using FluentValidation;

namespace Ecommerce.Application.Products;

// The rules for the whole list, shared by the add and the edit validators so they can't differ.
internal static class ProductSpecificationRules
{
    public static void ValidSpecifications<T>(this IRuleBuilderInitial<T, List<ProductSpecificationItem>?> rule)
    {
        rule.Must(items => items is null || items.Count <= Product.MaxSpecifications)
            .WithMessage($"A product can have at most {Product.MaxSpecifications} specifications")
            .Must(items => items is null || HaveDifferentNames(items))
            .WithMessage("Specification names must be different, ignoring upper and lower case");
    }

    // Null items and blank names are left to the item's own rules.
    private static bool HaveDifferentNames(List<ProductSpecificationItem> items)
    {
        List<string> names = [.. items.Where(item => !string.IsNullOrWhiteSpace(item?.Name)).Select(item => item.Name.Trim())];

        return names.Distinct(StringComparer.OrdinalIgnoreCase).Count() == names.Count;
    }
}
