namespace Ecommerce.Infrastructure.Data;

public sealed class SampleDataOptions
{
    // Fills an empty products table with the sample catalog at startup, in any environment.
    public bool SeedCatalog { get; set; }
}
