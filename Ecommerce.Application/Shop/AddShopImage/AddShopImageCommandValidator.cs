using Ecommerce.Application.Abstractions.Storage;
using FluentValidation;

namespace Ecommerce.Application.Shop.AddShopImage;

public class AddShopImageCommandValidator : AbstractValidator<AddShopImageCommand>
{
    public AddShopImageCommandValidator()
    {
        RuleFor(c => c.File).ValidImageFile();
    }
}
