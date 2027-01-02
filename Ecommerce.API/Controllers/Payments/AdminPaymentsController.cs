using Asp.Versioning;
using Ecommerce.API.Extensions;
using Ecommerce.API.Infrastructure;
using Ecommerce.Application.Abstractions.Auth;
using Ecommerce.Application.Abstractions.Messaging;
using Ecommerce.Application.Payments.AcceptPayment;
using Ecommerce.Application.Payments.MarkPaymentRefunded;
using Ecommerce.Domain.Abstractions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Ecommerce.API.Controllers.Payments;

// How an admin closes a payment that needs attention. Neither action calls the gateway or moves money.
[Route("api/v{v:apiVersion}/admin/payments")]
[ApiController]
[Authorize(Roles = Roles.Admin)]
public class AdminPaymentsController() : ControllerBase
{
    [MapToApiVersion(1)]
    [HttpPost("{id:guid}/refunded")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> MarkPaymentRefunded(Guid id, MarkPaymentRefundedRequest request, ICommandHandler<MarkPaymentRefundedCommand> handler, CancellationToken cancellationToken)
    {
        Result result = await handler.HandleAsync(new MarkPaymentRefundedCommand(id, request.Note), cancellationToken);

        if (result.IsFailure)
        {
            return result.Error.ToActionResult();
        }

        return NoContent();
    }

    [MapToApiVersion(1)]
    [HttpPost("{id:guid}/accept")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> AcceptPayment(Guid id, AcceptPaymentRequest request, ICommandHandler<AcceptPaymentCommand> handler, CancellationToken cancellationToken)
    {
        Result result = await handler.HandleAsync(new AcceptPaymentCommand(id, request.Note), cancellationToken);

        if (result.IsFailure)
        {
            return result.Error.ToActionResult();
        }

        return NoContent();
    }
}
