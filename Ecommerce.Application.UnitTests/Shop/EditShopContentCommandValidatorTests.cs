using Ecommerce.Application.Shop.EditShopContent;
using FluentValidation.Results;

namespace Ecommerce.Application.UnitTests.Shop;

public class EditShopContentCommandValidatorTests
{
    private static readonly EditShopContentCommandValidator Validator = new();

    private static readonly EditShopContentCommand Valid = new("Name", "Headline", "Footer", "# About\n\nText", "Delivery", "Returns", 1, null);

    [Fact]
    public void Validate_Should_Succeed_WhenEveryTextIsAtItsLimit()
    {
        EditShopContentCommand command = Valid with
        {
            Name = new string('a', 60),
            Headline = new string('a', 120),
            FooterText = new string('a', 300),
            AboutPage = new string('a', 10_000),
            DeliveryPage = new string('a', 10_000),
            ReturnsPage = new string('a', 10_000)
        };

        Assert.True(Validator.Validate(command).IsValid);
    }

    [Fact]
    public void Validate_Should_Succeed_WhenTheFooterAndThePagesAreEmpty()
    {
        EditShopContentCommand command = Valid with { FooterText = "", AboutPage = "", DeliveryPage = "", ReturnsPage = "" };

        Assert.True(Validator.Validate(command).IsValid);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("a\0b")]
    public void Validate_Should_Fail_WhenTheNameIsBlankOrHasNul(string name)
    {
        ValidationResult result = Validator.Validate(Valid with { Name = name });

        ValidationAssert.HasSingleError(result, "Name");
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("a\0b")]
    public void Validate_Should_Fail_WhenTheHeadlineIsBlankOrHasNul(string headline)
    {
        ValidationResult result = Validator.Validate(Valid with { Headline = headline });

        ValidationAssert.HasSingleError(result, "Headline");
    }

    [Theory]
    [InlineData("Name", 61)]
    [InlineData("Headline", 121)]
    [InlineData("FooterText", 301)]
    [InlineData("AboutPage", 10_001)]
    [InlineData("DeliveryPage", 10_001)]
    [InlineData("ReturnsPage", 10_001)]
    public void Validate_Should_Fail_WhenATextIsTooLong(string field, int length)
    {
        ValidationResult result = Validator.Validate(With(field, new string('a', length)));

        ValidationAssert.HasSingleError(result, field);
    }

    [Theory]
    [InlineData("FooterText")]
    [InlineData("AboutPage")]
    [InlineData("DeliveryPage")]
    [InlineData("ReturnsPage")]
    public void Validate_Should_Fail_WhenTheFooterOrAPageHasNul(string field)
    {
        ValidationResult result = Validator.Validate(With(field, "a\0b"));

        ValidationAssert.HasSingleError(result, field);
    }

    private static EditShopContentCommand With(string field, string value)
    {
        return field switch
        {
            "Name" => Valid with { Name = value },
            "Headline" => Valid with { Headline = value },
            "FooterText" => Valid with { FooterText = value },
            "AboutPage" => Valid with { AboutPage = value },
            "DeliveryPage" => Valid with { DeliveryPage = value },
            "ReturnsPage" => Valid with { ReturnsPage = value },
            _ => throw new ArgumentOutOfRangeException(nameof(field))
        };
    }
}
