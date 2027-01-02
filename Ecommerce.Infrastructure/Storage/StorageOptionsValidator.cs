using Microsoft.Extensions.Options;

namespace Ecommerce.Infrastructure.Storage;
internal sealed class StorageOptionsValidator : IValidateOptions<StorageOptions>
{
    public ValidateOptionsResult Validate(string? name, StorageOptions options)
    {
        // Running without storage is allowed: every storage call then answers "unavailable".
        if (string.IsNullOrWhiteSpace(options.Provider))
        {
            return ValidateOptionsResult.Success;
        }

        // A typo must not silently turn storage off.
        if (options.Provider is not (StorageOptions.AzureProvider or StorageOptions.S3Provider))
        {
            return ValidateOptionsResult.Fail(
                $"Storage:Provider '{options.Provider}' is unknown. Use '{StorageOptions.AzureProvider}' or '{StorageOptions.S3Provider}', or leave it empty to run without file storage.");
        }

        List<string> failures = options.Provider == StorageOptions.AzureProvider
            ? CheckAzure(options.Azure)
            : CheckS3(options.S3);

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    // The messages never include the values: a connection string holds the account key.
    private static List<string> CheckAzure(AzureStorageOptions options)
    {
        List<string> failures = [];

        Require(failures, options.ConnectionString, "Storage:Azure:ConnectionString", StorageOptions.AzureProvider);
        Require(failures, options.Container, "Storage:Azure:Container", StorageOptions.AzureProvider);

        return failures;
    }

    private static List<string> CheckS3(S3StorageOptions options)
    {
        List<string> failures = [];

        Require(failures, options.Bucket, "Storage:S3:Bucket", StorageOptions.S3Provider);
        Require(failures, options.Region, "Storage:S3:Region", StorageOptions.S3Provider);
        Require(failures, options.AccessKeyId, "Storage:S3:AccessKeyId", StorageOptions.S3Provider);
        Require(failures, options.SecretAccessKey, "Storage:S3:SecretAccessKey", StorageOptions.S3Provider);

        if (options.ServiceUrl is { } address
            && !(address.IsAbsoluteUri && (address.Scheme == Uri.UriSchemeHttp || address.Scheme == Uri.UriSchemeHttps)))
        {
            failures.Add("Storage:S3:ServiceUrl must be an http or https address, or empty for AWS S3.");
        }

        return failures;
    }

    private static void Require(List<string> failures, string? value, string setting, string provider)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            failures.Add($"{setting} is required when Storage:Provider is '{provider}'.");
        }
    }
}
