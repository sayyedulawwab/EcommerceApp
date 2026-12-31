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
        if (options.Provider != StorageOptions.AzureProvider)
        {
            return ValidateOptionsResult.Fail(
                $"Storage:Provider '{options.Provider}' is unknown. Use '{StorageOptions.AzureProvider}', or leave it empty to run without file storage.");
        }

        List<string> failures = [];

        // The messages never include the values: a connection string holds the account key.
        if (string.IsNullOrWhiteSpace(options.Azure.ConnectionString))
        {
            failures.Add("Storage:Azure:ConnectionString is required when Storage:Provider is 'Azure'.");
        }

        if (string.IsNullOrWhiteSpace(options.Azure.Container))
        {
            failures.Add("Storage:Azure:Container is required when Storage:Provider is 'Azure'.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
