using System.Text;
using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Products;

namespace Ecommerce.Domain.UnitTests.Products;

public class ImageTypeTests
{
    [Theory]
    [InlineData("FFD8FFE0", "image/jpeg")]
    [InlineData("89504E470D0A1A0A", "image/png")]
    [InlineData("524946460102030457454250", "image/webp")]
    public void Detect_Should_ReadTheTypeFromTheFirstBytes(string hex, string contentType)
    {
        using var content = new MemoryStream(Convert.FromHexString(hex));
        content.Position = 2;

        Result<ImageType> result = ImageType.Detect(content);

        Assert.Equal(contentType, result.Value.ContentType);
        Assert.Equal(0, content.Position);
    }

    [Theory]
    [InlineData("")]
    [InlineData("FFD8")]
    [InlineData("just some text in a .png")]
    [InlineData("GIF89a..........")]
    [InlineData("RIFF....WAVE....")]
    [InlineData("RIFF....WEB")]
    public void Detect_Should_Fail_WhenTheFileIsNotAnAcceptedPicture(string text)
    {
        using var content = new MemoryStream(Encoding.Latin1.GetBytes(text));

        Result<ImageType> result = ImageType.Detect(content);

        Assert.Equal(ImageType.Unsupported, result.Error);
    }
}
