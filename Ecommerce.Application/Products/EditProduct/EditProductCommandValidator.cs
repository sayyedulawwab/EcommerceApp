using Ecommerce.Domain.Products;
using FluentValidation;

namespace Ecommerce.Application.Products.EditProduct;
public class EditProductCommandValidator : AbstractValidator<EditProductCommand>
{
    public EditProductCommandValidator()
    {
        RuleFor(c => c.Id).NotEmpty();
        RuleFor(c => c.Name).NotEmpty().MaximumLength(ProductName.MaxLength);
        RuleFor(c => c.Description).NotEmpty().MaximumLength(ProductDescription.MaxLength);
        RuleFor(c => c.PriceBdt).NotNull().When(c => c.PriceUsd is null).WithMessage("Set a BDT price, a USD price or both.");
        RuleFor(c => c.PriceBdt).GreaterThan(0).PrecisionScale(ProductPrices.Precision, ProductPrices.Scale, true);
        RuleFor(c => c.PriceUsd).GreaterThan(0).PrecisionScale(ProductPrices.Precision, ProductPrices.Scale, true);
        RuleFor(c => c.Quantity).GreaterThanOrEqualTo(0);
        RuleFor(c => c.ExpectedQuantity).GreaterThanOrEqualTo(0);
        RuleFor(c => c.CategoryId).NotEmpty();
        RuleFor(c => c.Specifications).ValidSpecifications();
        RuleForEach(c => c.Specifications).NotNull().SetValidator(new ProductSpecificationItemValidator());
    }
}
