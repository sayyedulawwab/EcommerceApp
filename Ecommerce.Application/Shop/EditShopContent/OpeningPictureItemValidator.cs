using Ecommerce.Domain.Shop;
using FluentValidation;

namespace Ecommerce.Application.Shop.EditShopContent;

internal sealed class OpeningPictureItemValidator : AbstractValidator<OpeningPictureItem>
{
    public OpeningPictureItemValidator()
    {
        RuleFor(p => p.ImageId).NotEmpty();
        RuleFor(p => p.PhoneImageId).NotEqual(Guid.Empty);

        RuleFor(p => p.Tags)
            .Cascade(CascadeMode.Stop)
            .NotNull()
            .Must(tags => tags.Count <= OpeningPicture.MaxTags)
            .WithMessage($"The picture can have at most {OpeningPicture.MaxTags} price tags.")
            .Must(HaveEachProductOnce)
            .WithMessage("A product can have only one price tag.");

        // Too many tags get that one error, not one more for each of them.
        RuleForEach(p => p.Tags).NotNull().SetValidator(picture => new PriceTagItemValidator(picture.PhoneImageId is not null))
            .When(p => p.Tags is null || p.Tags.Count <= OpeningPicture.MaxTags);
    }

    // A null item is refused by its own rule.
    private static bool HaveEachProductOnce(List<PriceTagItem> tags)
    {
        List<Guid> productIds = [.. tags.Where(tag => tag is not null).Select(tag => tag.ProductId)];

        return productIds.Distinct().Count() == productIds.Count;
    }

    private sealed class PriceTagItemValidator : AbstractValidator<PriceTagItem>
    {
        public PriceTagItemValidator(bool onPhone)
        {
            RuleFor(t => t.ProductId).NotEmpty();
            RuleFor(t => t.X).InclusiveBetween(0, OpeningPicture.MaxPosition);
            RuleFor(t => t.Y).InclusiveBetween(0, OpeningPicture.MaxPosition);

            if (onPhone)
            {
                RuleFor(t => t.PhoneX).NotNull().InclusiveBetween(0, OpeningPicture.MaxPosition);
                RuleFor(t => t.PhoneY).NotNull().InclusiveBetween(0, OpeningPicture.MaxPosition);
            }
            else
            {
                const string NoPhonePicture = "'{PropertyName}' is only for a phone picture.";

                RuleFor(t => t.PhoneX).Null().WithMessage(NoPhonePicture);
                RuleFor(t => t.PhoneY).Null().WithMessage(NoPhonePicture);
            }
        }
    }
}
