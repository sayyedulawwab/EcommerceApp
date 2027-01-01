namespace Ecommerce.Infrastructure.Payments;

// Bound from the "SslCommerz" section. Without a store id and password, online payment isn't offered.
public sealed class SslCommerzOptions
{
    public const string SectionName = "SslCommerz";

    // The only gateway this app may talk to: it takes no real money.
    public const string SandboxHost = "sandbox.sslcommerz.com";

    public string? StoreId { get; init; }

    public string? StorePassword { get; init; }

    // Missing or empty means the sandbox.
    public Uri? GatewayUrl { get; init; }

    public bool IsConfigured => !string.IsNullOrWhiteSpace(StoreId) && !string.IsNullOrWhiteSpace(StorePassword);

    public Uri Address => GatewayUrl ?? new Uri($"https://{SandboxHost}");
}
