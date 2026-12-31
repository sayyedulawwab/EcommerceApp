using FluentValidation;

namespace Ecommerce.Application.Products.DeleteProductImage;

public class DeleteProductImageCommandValidator : AbstractValidator<DeleteProductImageCommand>
{
    public DeleteProductImageCommandValidator()
    {
        RuleFor(c => c.ProductId).NotEmpty();
        RuleFor(c => c.ImageId).NotEmpty();
    }
}
