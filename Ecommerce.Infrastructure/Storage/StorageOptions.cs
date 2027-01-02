namespace Ecommerce.Infrastructure.Storage;
public sealed class StorageOptions
{
    public const string AzureProvider = "Azure";
    public const string S3Provider = "S3";

    // Which implementation stores files. Missing or empty means no storage.
    public string? Provider { get; init; }

    public AzureStorageOptions Azure { get; init; } = new();

    public S3StorageOptions S3 { get; init; } = new();
}
