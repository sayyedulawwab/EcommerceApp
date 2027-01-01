using Ecommerce.Domain.Categories;
using Ecommerce.Domain.Products;
using Ecommerce.Domain.Shared;
using Ecommerce.Infrastructure.Data;

namespace Ecommerce.IntegrationTests.SampleData;

// The catalog that ships with the app, checked as a whole. No database and no storage.
public sealed class SampleCatalogTests
{
    private const string ValidProduct =
        """
        { "name": "Lamp", "description": "A lamp.", "bdt": 100, "stock": 1, "picture": "lamp.webp", "specifications": [] }
        """;

    [Fact]
    public void Load_ShouldGive12CategoriesAnd48ProductsWithTheirPictures_WhenReadingTheShippedCatalog()
    {
        // Act
        var catalog = SampleCatalog.Load(SampleCatalog.Folder, [], DateTime.UtcNow);

        // Assert
        Assert.Equal(12, catalog.NewCategories.Count);
        Assert.Equal(12, catalog.NewCategories.Select(category => category.Name).Distinct().Count());
        Assert.Equal(12, catalog.NewCategories.Select(category => category.Code).Distinct().Count());
        Assert.Equal(48, catalog.Products.Count);
        Assert.Equal(48, catalog.Products.Select(sample => sample.Product.Name).Distinct().Count());
        Assert.All(catalog.NewCategories, category => Assert.Equal(4, catalog.Products.Count(sample => sample.Product.CategoryId == category.Id)));
        Assert.All(catalog.Products, sample => Assert.Equal(ImageType.Webp, sample.Picture.ContentType));
        Assert.All(catalog.Products, sample => Assert.InRange(sample.Product.Specifications.Count, 3, 6));
        // At most 8 specification names in a category, so its filters stay short.
        Assert.All(
            catalog.Products.GroupBy(sample => sample.Product.CategoryId),
            category => Assert.InRange(category.SelectMany(sample => sample.Product.Specifications).Select(specification => specification.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count(), 1, 8));
        // Sold out, and nearly sold out, so a shop shows every state.
        Assert.Single(catalog.Products, sample => sample.Product.Quantity == 0);
        Assert.InRange(catalog.Products.Count(sample => sample.Product.Quantity is >= 1 and <= 3), 2, 3);
        // The newest 12 are one from each category.
        Assert.Equal(12, catalog.Products.OrderByDescending(sample => sample.Product.CreatedOnUtc).Take(12).Select(sample => sample.Product.CategoryId).Distinct().Count());
    }

    [Fact]
    public void SampleCatalog_ShouldNameEveryPictureInItsSources_AndShipNoOtherPicture()
    {
        // Arrange
        var catalog = SampleCatalog.Load(SampleCatalog.Folder, [], DateTime.UtcNow);
        string[] sources = File.ReadAllLines(Path.Combine(SampleCatalog.Folder, "SOURCES.md"));

        // Act
        SampleOpeningPicture opening = catalog.OpeningPicture!;
        string[] paths = [.. catalog.Products.Select(sample => sample.PicturePath), opening.PicturePath, opening.PhonePicturePath!];
        List<string> used = [.. paths.Select(path => Path.GetFileName(path)).Order(StringComparer.Ordinal)];
        List<string> shipped = [.. Directory.GetFiles(SampleCatalog.Folder, "*.webp").Select(Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal)];

        // Assert
        Assert.Equal(shipped, used);
        Assert.All(used, picture => Assert.Single(sources, line => line.StartsWith($"| `{picture}` |", StringComparison.Ordinal)));
    }

    [Fact]
    public void Load_ShouldGiveTheOpeningPictureItsTagsOnProductsOfTheCatalog()
    {
        // Act
        var catalog = SampleCatalog.Load(SampleCatalog.Folder, [], DateTime.UtcNow);

        // Assert
        Assert.NotNull(catalog.OpeningPicture);
        Assert.NotNull(catalog.OpeningPicture.PhoneImage);
        Assert.Equal(3, catalog.OpeningPicture.Picture.Tags.Count);
        Assert.All(catalog.OpeningPicture.Picture.Tags, tag => Assert.Single(catalog.Products, sample => sample.Product.Id == tag.ProductId));
    }

    [Fact]
    public void Load_ShouldThrow_WhenTheOpeningPictureTagsAProductTheCatalogDoesNotHave()
    {
        // Arrange
        string folder = WriteCatalog(
            """{ "categories": [], "openingPicture": { "picture": "lamp.webp", "tags": [ { "product": "Vase", "x": 1, "y": 1 } ] } }""");
        File.WriteAllBytes(Path.Combine(folder, "lamp.webp"), "RIFF0000WEBP"u8.ToArray());

        // Act
        InvalidDataException exception = Assert.Throws<InvalidDataException>(() => SampleCatalog.Load(folder, [], DateTime.UtcNow));

        // Assert
        Assert.Contains("Vase", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Load_ShouldReuseACategory_WhenOneHasTheSameName()
    {
        // Arrange
        var kitchen = Category.Create(CategoryName.Create("Kitchen").Value, CategoryCode.Create("OWN").Value, DateTime.UtcNow);

        // Act
        var catalog = SampleCatalog.Load(SampleCatalog.Folder, [kitchen], DateTime.UtcNow);

        // Assert
        Assert.Equal(11, catalog.NewCategories.Count);
        Assert.DoesNotContain(catalog.NewCategories, category => category.Name == kitchen.Name);
        Assert.Equal(4, catalog.Products.Count(sample => sample.Product.CategoryId == kitchen.Id));
    }

    [Fact]
    public void Load_ShouldReuseACategoryByItsCode_WhenNoneHasTheName()
    {
        // Arrange
        // A renamed category keeps KTCH. For Electronics, one category has the name and another the code.
        Category renamed = CreateCategory("Cookware", "KTCH");
        Category sameName = CreateCategory("Electronics", "OWN");
        Category sameCode = CreateCategory("Gadgets", "ELEC");

        // Act
        var catalog = SampleCatalog.Load(SampleCatalog.Folder, [renamed, sameCode, sameName], DateTime.UtcNow);

        // Assert
        Assert.Equal(10, catalog.NewCategories.Count);
        Assert.DoesNotContain(catalog.NewCategories, category => category.Code == renamed.Code || category.Code == sameCode.Code);
        Assert.Equal(4, catalog.Products.Count(sample => sample.Product.CategoryId == renamed.Id));
        Assert.Equal(4, catalog.Products.Count(sample => sample.Product.CategoryId == sameName.Id));
        Assert.DoesNotContain(catalog.Products, sample => sample.Product.CategoryId == sameCode.Id);
    }

    [Theory]
    [InlineData("not json", "catalog.json")]
    [InlineData("""{ "categories": null }""", "catalog.json")]
    [InlineData("""{ "categories": [ { "name": "A", "code": "A" } ] }""", "catalog.json")]
    [InlineData("""{ "categories": [], "extra": 1 }""", "catalog.json")]
    public void Load_ShouldThrow_WhenTheFileDoesNotHaveTheShape(string json, string named)
    {
        // Arrange
        string folder = WriteCatalog(json);

        // Act
        InvalidDataException exception = Assert.Throws<InvalidDataException>(() => SampleCatalog.Load(folder, [], DateTime.UtcNow));

        // Assert
        Assert.Contains(named, exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\"bdt\": 100", "\"bdt\": -1", "Lamp")] // breaks a domain rule
    [InlineData("\"stock\": 1", "\"stock\": -1", "Lamp")]
    [InlineData("lamp.webp", "missing.webp", "missing.webp")]
    [InlineData("lamp.webp", "catalog.json", "Lamp")] // not a picture
    public void Load_ShouldThrow_WhenAProductIsNotValid(string value, string replacement, string named)
    {
        // Arrange
        string product = ValidProduct.Replace(value, replacement, StringComparison.Ordinal);
        string folder = WriteCatalog($$"""{ "categories": [ { "name": "Home", "code": "HOME", "products": [ {{product}} ] } ] }""");
        File.WriteAllBytes(Path.Combine(folder, "lamp.webp"), "RIFF0000WEBP"u8.ToArray());

        // Act
        InvalidDataException exception = Assert.Throws<InvalidDataException>(() => SampleCatalog.Load(folder, [], DateTime.UtcNow));

        // Assert
        Assert.Contains(named, exception.Message, StringComparison.Ordinal);
    }

    private static Category CreateCategory(string name, string code)
    {
        return Category.Create(CategoryName.Create(name).Value, CategoryCode.Create(code).Value, DateTime.UtcNow);
    }

    private static string WriteCatalog(string json)
    {
        string folder = Directory.CreateTempSubdirectory("sample-catalog-").FullName;
        File.WriteAllText(Path.Combine(folder, "catalog.json"), json);

        return folder;
    }
}
