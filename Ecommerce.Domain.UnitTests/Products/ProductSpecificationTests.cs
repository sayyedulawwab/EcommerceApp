using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Products;

namespace Ecommerce.Domain.UnitTests.Products;

public class ProductSpecificationTests
{
    [Fact]
    public void Create_Should_RemoveSpacesAtBothEnds_WhenTheTextHasThem()
    {
        Result<ProductSpecification> result = ProductSpecification.Create("  Capacity ", " 1.7 L  ");

        Assert.True(result.IsSuccess);
        Assert.Equal("Capacity", result.Value.Name);
        Assert.Equal("1.7 L", result.Value.Value);
    }

    [Fact]
    public void Create_Should_Succeed_WhenTheTextIsAtTheLimitWithoutTheSpaces()
    {
        Result<ProductSpecification> result = ProductSpecification.Create($" {new string('n', 40)} ", $" {new string('v', 100)} ");

        Assert.True(result.IsSuccess);
    }

    [Theory]
    [InlineData(null, "Red")]
    [InlineData("   ", "Red")]
    [InlineData("Colour:", "Red")]
    [InlineData("Col\0our", "Red")]
    [InlineData("Colour", null)]
    [InlineData("Colour", "  ")]
    [InlineData("Colour", "Re\0d")]
    public void Create_Should_ReturnInvalid_WhenTheNameOrValueIsNotAllowed(string? name, string? value)
    {
        Result<ProductSpecification> result = ProductSpecification.Create(name, value);

        Assert.Equal(ProductSpecification.Invalid, result.Error);
    }

    [Theory]
    [InlineData(41, 1)]
    [InlineData(1, 101)]
    public void Create_Should_ReturnInvalid_WhenTheNameOrValueIsTooLong(int nameLength, int valueLength)
    {
        Result<ProductSpecification> result = ProductSpecification.Create(new string('n', nameLength), new string('v', valueLength));

        Assert.Equal(ProductSpecification.Invalid, result.Error);
    }

    [Fact]
    public void Create_Should_Succeed_WhenTheValueHasAColon()
    {
        Result<ProductSpecification> result = ProductSpecification.Create("Ratio", "16:9");

        Assert.True(result.IsSuccess);
    }
}
