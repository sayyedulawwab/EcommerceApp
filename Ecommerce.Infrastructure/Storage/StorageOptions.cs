namespace Ecommerce.Infrastructure.Storage;
public sealed class StorageOptions
{
    public const string AzureProvider = "Azure";

    // Which implementation stores files. Missing or empty means no storage.
    public string? Provider { get; init; }

    public AzureStorageOptions Azure { get; init; } = new();
}
