using System.Globalization;
using System.Net;
using System.Text.Json;
using Ecommerce.Application.Abstractions.Payments;
using Ecommerce.Application.Payments;
using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Payments;
using Ecommerce.Domain.Shared;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ecommerce.Infrastructure.Payments;

// SSLCommerz, sandbox only. Nothing here logs an address, an exception's message or anything the gateway wrote:
// they can hold the store password or personal data.
internal sealed class SslCommerzPaymentGateway(
    HttpClient client,
    IOptions<SslCommerzOptions> options,
    IOptions<OnlinePaymentOptions> payments,
    ILogger<SslCommerzPaymentGateway> logger)
    : IPaymentGateway
{
    public bool IsAvailable => options.Value.IsConfigured;

    private Uri Gateway => options.Value.Address;

    public async Task<Result<Uri>> StartAsync(string reference, Money amount, CancellationToken cancellationToken)
    {
        string returnAddress = payments.Value.ShopAddress(PaymentCallbackPaths.Return);

        var fields = new Dictionary<string, string>
        {
            ["store_id"] = options.Value.StoreId!,
            ["store_passwd"] = options.Value.StorePassword!,
            ["tran_id"] = reference,
            ["total_amount"] = amount.Amount.ToString("0.00", CultureInfo.InvariantCulture),
            ["currency"] = amount.Currency.Code,
            ["success_url"] = returnAddress,
            ["fail_url"] = returnAddress,
            ["cancel_url"] = returnAddress,
            ["ipn_url"] = payments.Value.ShopAddress(PaymentCallbackPaths.Notice),
            // The gateway requires a customer. It always gets this made-up one, never the order's name,
            // address, phone or email: a sandbox store can be shared with strangers.
            ["cus_name"] = "Sample Customer",
            ["cus_email"] = "customer@example.com",
            ["cus_add1"] = "1 Sample Street",
            ["cus_city"] = "Dhaka",
            ["cus_postcode"] = "1000",
            ["cus_country"] = "Bangladesh",
            ["cus_phone"] = "01700000000",
            ["shipping_method"] = "NO",
            ["num_of_item"] = "1",
            ["emi_option"] = "0",
            ["product_name"] = "Order",
            ["product_category"] = "general",
            ["product_profile"] = "general",
        };

        using var content = new FormUrlEncodedContent(fields);
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(Gateway, "/gwprocess/v4/api.php"))
        {
            Content = content,
        };

        Uri? page = await AskAsync(request, PageOf, cancellationToken);

        if (page is null)
        {
            return Result.Failure<Uri>(PaymentErrors.GatewayUnavailable);
        }

        return page;
    }

    // The browser is only sent to a page of the gateway that was asked.
    private Uri? PageOf(JsonElement answer)
    {
        if (Text(answer, "status") != "SUCCESS"
            || !Uri.TryCreate(Text(answer, "GatewayPageURL"), UriKind.Absolute, out Uri? page)
            || page.Scheme != Uri.UriSchemeHttps
            || page.Host != Gateway.Host)
        {
            logger.LogWarning("The payment gateway refused to open a payment page");

            return null;
        }

        return page;
    }

    // Null when there is no usable answer: not reached, too slow, an error status, not a JSON object, a value that
    // can't be read, or what `read` can't use.
    private async Task<T?> AskAsync<T>(
        HttpRequestMessage request, Func<JsonElement, T?> read, CancellationToken cancellationToken)
        where T : class
    {
        try
        {
            using HttpResponseMessage response = await client.SendAsync(request, cancellationToken);

            if (response.StatusCode != HttpStatusCode.OK)
            {
                logger.LogWarning("The payment gateway answered with status {Status}", (int)response.StatusCode);

                return null;
            }

            // The bytes are read as JSON's UTF-8, whatever charset the answer names.
            await using Stream body = await response.Content.ReadAsStreamAsync(cancellationToken);
            using JsonDocument answer = await JsonDocument.ParseAsync(body, cancellationToken: cancellationToken);

            if (answer.RootElement.ValueKind != JsonValueKind.Object)
            {
                logger.LogWarning("The payment gateway's answer couldn't be read");

                return null;
            }

            try
            {
                return read(answer.RootElement);
            }
            catch (InvalidOperationException)
            {
                // A text that parses but can't be decoded, such as half of a surrogate pair.
#pragma warning disable S6667 // The exception is left out: it may quote what the gateway wrote.
                logger.LogWarning("The payment gateway's answer couldn't be read");
#pragma warning restore S6667

                return null;
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException
            || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
#pragma warning disable S6667 // The exception is left out: its message may hold the address, and so the password.
            logger.LogWarning("The payment gateway could not be reached: {Failure}", exception.GetType().Name);
#pragma warning restore S6667

            return null;
        }
    }

    // The gateway writes most numbers as text, but not all of them.
    private static string? Text(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out JsonElement value))
        {
            return null;
        }

        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.GetRawText(),
            _ => null,
        };
    }
}
