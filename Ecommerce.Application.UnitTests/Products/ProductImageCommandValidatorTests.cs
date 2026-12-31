using Ecommerce.Application.Products.AddProductImage;
using Ecommerce.Application.Products.DeleteProductImage;

namespace Ecommerce.Application.UnitTests.Products;

public class ProductImageCommandValidatorTests
{
    private static readonly AddProductImageCommandValidator AddValidator = new();
    private static readonly DeleteProductImageCommandValidator DeleteValidator = new();
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0];
    private static readonly DeleteProductImageCommand ValidDeleteCommand = new(Guid.CreateVersion7(), Guid.CreateVersion7());

    [Fact]
    public void Validate_Should_ReturnNoErrors_WhenCommandsAreValid()
    {
        using var file = new MemoryStream(Jpeg);

        Assert.True(AddValidator.Validate(new AddProductImageCommand(Guid.CreateVersion7(), file)).IsValid);
        Assert.True(DeleteValidator.Validate(ValidDeleteCommand).IsValid);
    }

    [Theory]
    [InlineData("")]
    [InlineData("text")]
    public void Validate_Should_ReturnError_WhenTheFileIsEmptyOrNotAPicture(string content)
    {
        using var file = new MemoryStream(System.Text.Encoding.ASCII.GetBytes(content));

        ValidationAssert.HasSingleError(AddValidator.Validate(new AddProductImageCommand(Guid.CreateVersion7(), file)), "File");
    }

    [Fact]
    public void Validate_Should_ReturnError_WhenThereIsNoFile()
    {
        ValidationAssert.HasSingleError(AddValidator.Validate(new AddProductImageCommand(Guid.CreateVersion7(), null!)), "File");
    }

    [Fact]
    public void Validate_Should_ReturnError_WhenAnIdIsEmpty()
    {
        using var file = new MemoryStream(Jpeg);

        ValidationAssert.HasSingleError(AddValidator.Validate(new AddProductImageCommand(Guid.Empty, file)), "ProductId");
        ValidationAssert.HasSingleError(DeleteValidator.Validate(ValidDeleteCommand with { ProductId = Guid.Empty }), "ProductId");
        ValidationAssert.HasSingleError(DeleteValidator.Validate(ValidDeleteCommand with { ImageId = Guid.Empty }), "ImageId");
    }
}
