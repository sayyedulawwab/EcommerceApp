using Ecommerce.Domain.Products;
using Microsoft.Extensions.Options;

namespace Ecommerce.Application.Payments;

public sealed class OnlinePaymentOptionsValidator : IValidateOptions<OnlinePaymentOptions>
{
    public ValidateOptionsResult Validate(string? name, OnlinePaymentOptions options)
    {
        List<string> failures = [];

        if (options.ShopUrl is { } shop && !IsOrigin(shop))
        {
            failures.Add("Payments:ShopUrl must be an http or https address without a path, such as https://shop.example.com.");
        }

        CheckAmount(failures, nameof(options.MinimumAmountBdt), options.MinimumAmountBdt);
        CheckAmount(failures, nameof(options.MinimumAmountUsd), options.MinimumAmountUsd);

        if (options.WindowMinutes is < 1 or > 1440)
        {
            failures.Add("Payments:WindowMinutes must be between 1 and 1440.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static void CheckAmount(List<string> failures, string setting, decimal? amount)
    {
        if (amount is { } value && (value is < 0 or > ProductPrices.MaxAmount || decimal.Round(value, ProductPrices.Scale) != value))
        {
            failures.Add($"Payments:{setting} must be 0 or more, with at most 2 decimal places.");
        }
    }

    private static bool IsOrigin(Uri uri)
    {
        return uri.IsAbsoluteUri
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            && uri.UserInfo.Length == 0
            && uri.PathAndQuery == "/"
            && uri.Fragment.Length == 0;
    }
}
