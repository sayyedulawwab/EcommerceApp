using Ecommerce.Domain.Products;
using FluentValidation;

namespace Ecommerce.Application.Products.AddProductImage;

public class AddProductImageCommandValidator : AbstractValidator<AddProductImageCommand>
{
    public AddProductImageCommandValidator()
    {
        RuleFor(c => c.ProductId).NotEmpty();

        // The size limit is not here: a file over it is a 413, not a validation error.
        RuleFor(c => c.File)
            .Cascade(CascadeMode.Stop)
            .NotNull()
            .Must(file => file.Length > 0).WithMessage("The file is empty")
            .Must(file => ImageType.Detect(file).IsSuccess).WithMessage(ImageType.Unsupported.Description);
    }
}
