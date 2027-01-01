using System.Text.Json;
using System.Text.Json.Serialization;
using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Categories;
using Ecommerce.Domain.Products;
using Ecommerce.Domain.Shared;
using Ecommerce.Domain.Shop;

namespace Ecommerce.Infrastructure.Data;

// The sample opening picture of the home page, with the files its pictures come from.
public sealed record SampleOpeningPicture(
    ShopImage Image,
    string PicturePath,
    ShopImage? PhoneImage,
    string? PhonePicturePath,
    OpeningPicture Picture);

// The sample shop in Data/SampleCatalog: catalog.json, one picture per product and the opening picture.
public sealed class SampleCatalog
{
    public static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "Data", "SampleCatalog");

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        // A misspelled or missing property fails instead of leaving a value empty.
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        NumberHandling = JsonNumberHandling.Strict
    };

    private SampleCatalog(IReadOnlyList<Category> newCategories, IReadOnlyList<SampleProduct> products, SampleOpeningPicture? openingPicture)
    {
        NewCategories = newCategories;
        Products = products;
        OpeningPicture = openingPicture;
    }

    // The categories to add. One that exists with the same name or code is left out: the products go into it.
    public IReadOnlyList<Category> NewCategories { get; }

    public IReadOnlyList<SampleProduct> Products { get; }

    public SampleOpeningPicture? OpeningPicture { get; }

    // Everything goes through the domain factories. A bad file throws InvalidDataException.
    public static SampleCatalog Load(string folder, IReadOnlyCollection<Category> existingCategories, DateTime createdOnUtc)
    {
        CatalogFile file = Read(Path.Combine(folder, "catalog.json"));

        List<Category> newCategories = [];
        List<SampleProduct> products = [];

        for (int categoryIndex = 0; categoryIndex < file.Categories.Count; categoryIndex++)
        {
            CategoryEntry entry = file.Categories[categoryIndex];
            CategoryName name = Required(CategoryName.Create(entry.Name), entry.Name);

            CategoryCode code = Required(CategoryCode.Create(entry.Code), entry.Name);

            // Both are unique, so a new category can take neither. The name comes first: it says what the category holds.
            Category? category = existingCategories.FirstOrDefault(existing => existing.Name == name)
                ?? existingCategories.FirstOrDefault(existing => existing.Code == code);

            if (category is null)
            {
                category = Category.Create(name, code, createdOnUtc);
                newCategories.Add(category);
            }

            for (int productIndex = 0; productIndex < entry.Products.Count; productIndex++)
            {
                // The shop lists the newest first: the first product of every category, then the second ones,
                // so that each page shows a mix.
                DateTime productCreatedOnUtc = createdOnUtc.AddSeconds(-(productIndex * file.Categories.Count + categoryIndex));

                products.Add(CreateProduct(folder, entry.Products[productIndex], category.Id, productCreatedOnUtc));
            }
        }

        SampleOpeningPicture? openingPicture = file.OpeningPicture is null
            ? null
            : CreateOpeningPicture(folder, file.OpeningPicture, products, createdOnUtc);

        return new SampleCatalog(newCategories, products, openingPicture);
    }

    private static CatalogFile Read(string path)
    {
        try
        {
            using FileStream stream = File.OpenRead(path);

            return JsonSerializer.Deserialize<CatalogFile>(stream, JsonOptions)
                ?? throw new InvalidDataException($"'{path}' holds no catalog.");
        }
        catch (Exception exception) when (exception is JsonException or IOException)
        {
            throw new InvalidDataException($"Could not read '{path}': {exception.Message}", exception);
        }
    }

    private static SampleProduct CreateProduct(string folder, ProductEntry entry, CategoryId categoryId, DateTime createdOnUtc)
    {
        List<ProductSpecification> specifications =
        [
            .. entry.Specifications.Select(specification =>
                Required(ProductSpecification.Create(specification.Name, specification.Value), entry.Name)),
        ];

        Product product = Required(
            Product.Create(
                Required(ProductName.Create(entry.Name), entry.Name),
                Required(ProductDescription.Create(entry.Description), entry.Name),
                Required(ProductPrices.Create(entry.Bdt, entry.Usd), entry.Name),
                specifications,
                entry.Stock,
                categoryId,
                createdOnUtc),
            entry.Name);

        (ImageType type, long size, string picturePath) = ReadPicture(folder, entry.Picture, entry.Name);
        ProductImage image = Required(ProductImage.Create(product.Id, type, size, [], createdOnUtc), entry.Name);

        return new SampleProduct(product, image, picturePath);
    }

    private static SampleOpeningPicture CreateOpeningPicture(string folder, OpeningPictureEntry entry, List<SampleProduct> products, DateTime createdOnUtc)
    {
        const string Name = "opening picture";

        (ImageType type, long size, string path) = ReadPicture(folder, entry.Picture, Name);
        ShopImage image = Required(ShopImage.Create(type, size, createdOnUtc), Name);

        ShopImage? phoneImage = null;
        string? phonePath = null;

        if (entry.PhonePicture is not null)
        {
            (ImageType phoneType, long phoneSize, phonePath) = ReadPicture(folder, entry.PhonePicture, Name);
            phoneImage = Required(ShopImage.Create(phoneType, phoneSize, createdOnUtc), Name);
        }

        List<PriceTag> tags =
        [
            .. entry.Tags.Select(tag =>
            {
                Product product = products.Select(sample => sample.Product).FirstOrDefault(product => product.Name.Value == tag.Product)
                    ?? throw new InvalidDataException($"The sample catalog's {Name} tags '{tag.Product}', which it doesn't have.");

                return new PriceTag(product.Id, tag.X, tag.Y, tag.PhoneX, tag.PhoneY);
            }),
        ];

        OpeningPicture picture = Required(Domain.Shop.OpeningPicture.Create(image.Id, phoneImage?.Id, tags), Name);

        return new SampleOpeningPicture(image, path, phoneImage, phonePath, picture);
    }

    private static (ImageType Type, long Size, string Path) ReadPicture(string folder, string fileName, string owner)
    {
        string path = Path.Combine(folder, fileName);

        if (!File.Exists(path))
        {
            throw new InvalidDataException($"The picture '{fileName}' of '{owner}' is missing.");
        }

        using FileStream picture = File.OpenRead(path);

        return (Required(ImageType.Detect(picture), owner), picture.Length, path);
    }

    private static T Required<T>(Result<T> result, string entry)
    {
        return result.IsSuccess
            ? result.Value
            : throw new InvalidDataException($"The sample catalog's '{entry}' is not valid: {result.Error.Description}");
    }

    private sealed record CatalogFile(IReadOnlyList<CategoryEntry> Categories, OpeningPictureEntry? OpeningPicture = null);

    private sealed record OpeningPictureEntry(string Picture, IReadOnlyList<PriceTagEntry> Tags, string? PhonePicture = null);

    private sealed record PriceTagEntry(string Product, decimal X, decimal Y, decimal? PhoneX = null, decimal? PhoneY = null);

    private sealed record CategoryEntry(string Name, string Code, IReadOnlyList<ProductEntry> Products);

    private sealed record ProductEntry(
        string Name,
        string Description,
        decimal Bdt,
        int Stock,
        string Picture,
        IReadOnlyList<SpecificationEntry> Specifications,
        decimal? Usd = null);

    private sealed record SpecificationEntry(string Name, string Value);
}
