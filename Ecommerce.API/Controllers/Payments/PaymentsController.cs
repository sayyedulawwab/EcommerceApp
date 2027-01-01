using Asp.Versioning;
using Ecommerce.API.Extensions;
using Ecommerce.API.Infrastructure;
using Ecommerce.Application.Abstractions.Messaging;
using Ecommerce.Application.Abstractions.Payments;
using Ecommerce.Application.Payments;
using Ecommerce.Application.Payments.RecordPayment;
using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Payments;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace Ecommerce.API.Controllers.Payments;

// Where the payment gateway comes back to. Both addresses are open to anyone and exempt from the CSRF header
// (they are called from the gateway's site), so neither proves anything: they only take our reference, and the
// gateway is then asked about it. The auth cookies are SameSite=Strict, so a browser coming from the gateway
// doesn't send them here.
[Route("api/v{v:apiVersion}/payments/sslcommerz")]
[ApiController]
[AllowAnonymous]
public class PaymentsController() : ControllerBase
{
    private const int MaxBodyBytes = 64 * 1024;

    private const string FormContentType = "application/x-www-form-urlencoded";

    // The customer's browser, sent back by the gateway's page. It goes on to the shop's page of the order. The
    // address is made of our own setting and the order's id, never of anything in the request.
    [MapToApiVersion(1)]
    [HttpPost("return")]
    [Consumes(FormContentType)]
    [EnableRateLimiting(PaymentCallbacksRateLimitOptions.PolicyName)]
    [RequestSizeLimit(MaxBodyBytes)]
    [ReadFormBeforeBinding]
    [ProducesResponseType(StatusCodes.Status303SeeOther)]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status413PayloadTooLarge, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
    public async Task<IActionResult> Return(
        [FromForm(Name = "tran_id")] string? reference,
        ICommandHandler<RecordPaymentCommand, RecordPaymentResponse> handler,
        IOptions<OnlinePaymentOptions> options,
        IPaymentGateway gateway,
        CancellationToken cancellationToken)
    {
        // Before the reference is looked at: without a gateway there may be no shop address to redirect to.
        if (!gateway.IsAvailable)
        {
            return PaymentErrors.NotAvailable.ToActionResult();
        }

        Result<RecordPaymentResponse> result = await handler.HandleAsync(new RecordPaymentCommand(reference), cancellationToken);

        // A reference that can't be one of ours is treated like one nobody has.
        if (result.IsFailure && result.Error is not ValidationError)
        {
            return result.Error.ToActionResult();
        }

        Guid? orderId = result.IsSuccess ? result.Value.OrderId : null;

        Response.Headers.Location = options.Value.ShopAddress(orderId is null ? "/orders" : $"/orders/{orderId}");

        return StatusCode(StatusCodes.Status303SeeOther);
    }

    // The gateway's own server, telling us of a payment. It is how a payment is recorded when the customer's
    // browser never comes back.
    [MapToApiVersion(1)]
    [HttpPost("ipn")]
    [Consumes(FormContentType)]
    [EnableRateLimiting(PaymentCallbacksRateLimitOptions.PolicyName)]
    [RequestSizeLimit(MaxBodyBytes)]
    [ReadFormBeforeBinding]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status413PayloadTooLarge, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
    public async Task<IActionResult> Notice(
        [FromForm(Name = "tran_id")] string? reference,
        ICommandHandler<RecordPaymentCommand, RecordPaymentResponse> handler,
        IPaymentGateway gateway,
        CancellationToken cancellationToken)
    {
        if (!gateway.IsAvailable)
        {
            return PaymentErrors.NotAvailable.ToActionResult();
        }

        Result<RecordPaymentResponse> result = await handler.HandleAsync(new RecordPaymentCommand(reference), cancellationToken);

        if (result.IsFailure && result.Error is not ValidationError)
        {
            return result.Error.ToActionResult();
        }

        return Ok();
    }
}
