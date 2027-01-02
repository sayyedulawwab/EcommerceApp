namespace Ecommerce.Infrastructure.Storage;
public sealed class S3StorageOptions
{
    public string? Bucket { get; init; }
    public string? Region { get; init; }
    public string? AccessKeyId { get; init; }
    public string? SecretAccessKey { get; init; }

    // Only for an S3 emulator. Empty means AWS S3 in the region above.
    public Uri? ServiceUrl { get; init; }
}
