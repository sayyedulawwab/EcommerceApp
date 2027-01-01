using Ecommerce.Domain.Shop;
using FluentValidation;

namespace Ecommerce.Application.Shop.EditShopContent;
public class EditShopContentCommandValidator : AbstractValidator<EditShopContentCommand>
{
    private const string NulMessage = "'{PropertyName}' can't contain the NUL character.";

    public EditShopContentCommandValidator()
    {
        RuleFor(c => c.Name).NotEmpty().MaximumLength(ShopName.MaxLength).Must(HaveNoNul).WithMessage(NulMessage);
        RuleFor(c => c.Headline).NotEmpty().MaximumLength(ShopHeadline.MaxLength).Must(HaveNoNul).WithMessage(NulMessage);

        // The footer and the pages may be empty.
        RuleFor(c => c.FooterText).NotNull().MaximumLength(ShopFooterText.MaxLength).Must(HaveNoNul).WithMessage(NulMessage);
        RuleFor(c => c.AboutPage).NotNull().MaximumLength(ShopPage.MaxLength).Must(HaveNoNul).WithMessage(NulMessage);
        RuleFor(c => c.DeliveryPage).NotNull().MaximumLength(ShopPage.MaxLength).Must(HaveNoNul).WithMessage(NulMessage);
        RuleFor(c => c.ReturnsPage).NotNull().MaximumLength(ShopPage.MaxLength).Must(HaveNoNul).WithMessage(NulMessage);

        // Skipped when there is no picture.
        RuleFor(c => c.OpeningPicture!).SetValidator(new OpeningPictureItemValidator());
    }

    // PostgreSQL can't store it in text.
    private static bool HaveNoNul(string? value) => value is null || !value.Contains('\0', StringComparison.Ordinal);
}
