using Asp.Versioning;
using Ecommerce.API.Extensions;
using Ecommerce.API.Infrastructure;
using Ecommerce.Application.Abstractions.Auth;
using Ecommerce.Application.Abstractions.Messaging;
using Ecommerce.Application.Coupons;
using Ecommerce.Application.Coupons.AddCoupon;
using Ecommerce.Application.Coupons.DeleteCoupon;
using Ecommerce.Application.Coupons.EditCoupon;
using Ecommerce.Application.Coupons.GetCoupons;
using Ecommerce.Domain.Abstractions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Ecommerce.API.Controllers.Coupons;
[Route("api/v{v:apiVersion}/coupons")]
[ApiController]
[Authorize(Roles = Roles.Admin)]
public class CouponsController() : ControllerBase
{
    [MapToApiVersion(1)]
    [HttpPost]
    [ProducesResponseType(typeof(IdResponse), StatusCodes.Status201Created, "application/json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> AddCoupon(AddCouponRequest request, ICommandHandler<AddCouponCommand, Guid> handler, CancellationToken cancellationToken)
    {
        var command = new AddCouponCommand(request.Code, request.PercentOff, request.StartsOn.UtcDateTime, request.ExpiresOn.UtcDateTime, request.MaxRedemptions);

        Result<Guid> result = await handler.HandleAsync(command, cancellationToken);

        if (result.IsFailure)
        {
            return result.Error.ToActionResult();
        }

        return Created(string.Empty, new IdResponse(result.Value));
    }

    [MapToApiVersion(1)]
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<CouponResponse>), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    public async Task<IActionResult> GetCoupons(IQueryHandler<GetCouponsQuery, IReadOnlyList<CouponResponse>> handler, CancellationToken cancellationToken)
    {
        var query = new GetCouponsQuery();

        Result<IReadOnlyList<CouponResponse>> result = await handler.HandleAsync(query, cancellationToken);

        if (result.IsFailure)
        {
            return result.Error.ToActionResult();
        }

        return Ok(result.Value);
    }

    [MapToApiVersion(1)]
    [HttpPut("{id:guid}")]
    [ProducesResponseType(typeof(IdResponse), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> EditCoupon(Guid id, EditCouponRequest request, ICommandHandler<EditCouponCommand, Guid> handler, CancellationToken cancellationToken)
    {
        var command = new EditCouponCommand(id, request.PercentOff, request.StartsOn.UtcDateTime, request.ExpiresOn.UtcDateTime, request.MaxRedemptions);

        Result<Guid> result = await handler.HandleAsync(command, cancellationToken);

        if (result.IsFailure)
        {
            return result.Error.ToActionResult();
        }

        return Ok(new IdResponse(result.Value));
    }

    [MapToApiVersion(1)]
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(typeof(IdResponse), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> DeleteCoupon(Guid id, ICommandHandler<DeleteCouponCommand, Guid> handler, CancellationToken cancellationToken)
    {
        var command = new DeleteCouponCommand(id);

        Result<Guid> result = await handler.HandleAsync(command, cancellationToken);

        if (result.IsFailure)
        {
            return result.Error.ToActionResult();
        }

        return Ok(new IdResponse(result.Value));
    }
}
