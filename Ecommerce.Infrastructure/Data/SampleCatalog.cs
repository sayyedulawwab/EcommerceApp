using System.Text.Json;
using System.Text.Json.Serialization;
using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Categories;
using Ecommerce.Domain.Products;

namespace Ecommerce.Infrastructure.Data;

// The sample products in Data/SampleCatalog: catalog.json and one picture per product.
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

    private SampleCatalog(IReadOnlyList<Category> newCategories, IReadOnlyList<SampleProduct> products)
    {
        NewCategories = newCategories;
        Products = products;
    }

    // The categories to add. One that exists with the same name or code is left out: the products go into it.
    public IReadOnlyList<Category> NewCategories { get; }

    public IReadOnlyList<SampleProduct> Products { get; }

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

        return new SampleCatalog(newCategories, products);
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

        string picturePath = Path.Combine(folder, entry.Picture);

        if (!File.Exists(picturePath))
        {
            throw new InvalidDataException($"The picture '{entry.Picture}' of '{entry.Name}' is missing.");
        }

        using FileStream picture = File.OpenRead(picturePath);

        if (picture.Length > ProductImage.MaxSizeInBytes)
        {
            throw new InvalidDataException($"The picture '{entry.Picture}' of '{entry.Name}' is too large.");
        }

        return new SampleProduct(product, picturePath, Required(ImageType.Detect(picture), entry.Name));
    }

    private static T Required<T>(Result<T> result, string entry)
    {
        return result.IsSuccess
            ? result.Value
            : throw new InvalidDataException($"The sample catalog's '{entry}' is not valid: {result.Error.Description}");
    }

    private sealed record CatalogFile(IReadOnlyList<CategoryEntry> Categories);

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
