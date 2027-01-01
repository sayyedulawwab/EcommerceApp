using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Payments;
using Ecommerce.Domain.Shared;

namespace Ecommerce.Application.Abstractions.Payments;

public interface IPaymentGateway
{
    // False when no gateway is set up: then nothing offers online payment.
    bool IsAvailable { get; }

    // Opens a payment page for this amount under our own reference.
    Task<Result<Uri>> StartAsync(string reference, Money amount, CancellationToken cancellationToken);

    // What the gateway itself says was tried under this reference. An empty list means nothing was; a failure
    // means it gave no answer.
    Task<Result<IReadOnlyList<GatewayTransaction>>> FindAsync(string reference, CancellationToken cancellationToken);
}
