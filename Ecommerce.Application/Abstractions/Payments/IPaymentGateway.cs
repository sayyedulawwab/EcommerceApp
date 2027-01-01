using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Shared;

namespace Ecommerce.Application.Abstractions.Payments;

public interface IPaymentGateway
{
    // False without a store id and password: online payment isn't offered then.
    bool IsAvailable { get; }

    // Opens a payment page for one attempt and returns its address. Fails with PaymentErrors.GatewayUnavailable
    // when the gateway can't be reached or refuses.
    Task<Result<Uri>> StartAsync(string reference, Money amount, CancellationToken cancellationToken);
}
