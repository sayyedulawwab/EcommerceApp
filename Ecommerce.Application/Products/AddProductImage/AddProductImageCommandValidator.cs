using Ecommerce.Application.Abstractions.Storage;
using FluentValidation;

namespace Ecommerce.Application.Products.AddProductImage;

public class AddProductImageCommandValidator : AbstractValidator<AddProductImageCommand>
{
    public AddProductImageCommandValidator()
    {
        RuleFor(c => c.ProductId).NotEmpty();
        RuleFor(c => c.File).ValidImageFile();
    }
}
