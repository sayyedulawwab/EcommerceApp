using Ecommerce.Domain.Products;
using FluentValidation;

namespace Ecommerce.Application.Products;

// Used by the add and the edit validators. Lengths are counted without the spaces at both ends, which aren't saved.
public class ProductSpecificationItemValidator : AbstractValidator<ProductSpecificationItem>
{
    public ProductSpecificationItemValidator()
    {
        RuleFor(s => s.Name)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .Must(name => name.Trim().Length <= ProductSpecification.MaxNameLength)
            .WithMessage($"A name can be at most {ProductSpecification.MaxNameLength} characters")
            .Must(name => !name.Contains(':', StringComparison.Ordinal))
            .WithMessage("A name can't contain a colon")
            .Must(name => !name.Contains('\0', StringComparison.Ordinal))
            .WithMessage("A name can't contain the NUL character");

        RuleFor(s => s.Value)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .Must(value => value.Trim().Length <= ProductSpecification.MaxValueLength)
            .WithMessage($"A value can be at most {ProductSpecification.MaxValueLength} characters")
            .Must(value => !value.Contains('\0', StringComparison.Ordinal))
            .WithMessage("A value can't contain the NUL character");
    }
}
