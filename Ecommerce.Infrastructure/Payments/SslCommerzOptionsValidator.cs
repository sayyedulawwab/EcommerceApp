using Ecommerce.Application.Payments;
using Microsoft.Extensions.Options;

namespace Ecommerce.Infrastructure.Payments;

internal sealed class SslCommerzOptionsValidator(IOptions<OnlinePaymentOptions> payments) : IValidateOptions<SslCommerzOptions>
{
    public ValidateOptionsResult Validate(string? name, SslCommerzOptions options)
    {
        // Without a store nothing is sent anywhere, so the other settings don't matter.
        if (!options.IsConfigured)
        {
            return ValidateOptionsResult.Success;
        }

        List<string> failures = [];

        // The whole host is compared, not a prefix: sandbox.sslcommerz.com.example.com is not the sandbox.
        // The messages never include the values.
        Uri gateway = options.Address;

        if (!gateway.IsAbsoluteUri
            || gateway.Scheme != Uri.UriSchemeHttps
            || gateway.Host != SslCommerzOptions.SandboxHost
            || !gateway.IsDefaultPort
            || gateway.UserInfo.Length > 0)
        {
            failures.Add($"SslCommerz:GatewayUrl must be https://{SslCommerzOptions.SandboxHost}: only the sandbox is allowed.");
        }

        if (payments.Value.ShopUrl is null)
        {
            failures.Add("Payments:ShopUrl is required when a SslCommerz store id and password are set.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
