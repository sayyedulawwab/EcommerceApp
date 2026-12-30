namespace Ecommerce.Infrastructure.Storage;
public sealed class AzureStorageOptions
{
    public string? ConnectionString { get; init; }
    public string? Container { get; init; }
}
