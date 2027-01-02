using System.Text.Json.Serialization;

namespace Ecommerce.API.Controllers.Payments;

public record MarkPaymentRefundedRequest
{
    [JsonRequired] public required string Note { get; init; }
}
