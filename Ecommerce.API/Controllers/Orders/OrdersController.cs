using Asp.Versioning;
using Ecommerce.API.Extensions;
using Ecommerce.API.Infrastructure;
using Ecommerce.Application.Abstractions.Auth;
using Ecommerce.Application.Abstractions.Messaging;
using Ecommerce.Application.Abstractions.Paging;
using Ecommerce.Application.Orders;
using Ecommerce.Application.Orders.CancelOrder;
using Ecommerce.Application.Orders.GetOrderById;
using Ecommerce.Application.Orders.GetOrderQuote;
using Ecommerce.Application.Orders.PlaceOrder;
using Ecommerce.Application.Orders.SearchOrders;
using Ecommerce.Application.Payments.StartPayment;
using Ecommerce.Domain.Abstractions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace Ecommerce.API.Controllers.Orders;
[Route("api/v{v:apiVersion}/orders")]
[ApiController]
[Authorize]
public class OrdersController() : ControllerBase
{
    // The most items a quote takes are about 10 KB.
    private const int MaxQuoteBodyInBytes = 64 * 1024;

    [MapToApiVersion(1)]
    [HttpPost]
    // 200 when an earlier request already placed this order.
    [ProducesResponseType(typeof(IdResponse), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(IdResponse), StatusCodes.Status201Created, "application/json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> PlaceOrder([FromBody] PlaceOrderRequest request, ICommandHandler<PlaceOrderCommand, PlacedOrderResponse> handler, CancellationToken cancellationToken)
    {
        Claim? userIdClaim = User?.FindFirst(ClaimTypes.NameIdentifier);
        if (userIdClaim == null || string.IsNullOrEmpty(userIdClaim.Value))
        {
            return RequestErrors.Unauthenticated.ToActionResult();
        }
        var userId = Guid.Parse(userIdClaim.Value);

        // The JSON reader accepts null as a list item, whatever the type says. The validator rejects it.
        var items = request.Items.Select(item =>
            item is null ? null! : new OrderStockItem(item.ProductId, item.Quantity))
            .ToList();

        PlaceOrderAddressRequest address = request.Address;

        var command = new PlaceOrderCommand(
            userId,
            request.Market,
            items,
            request.PaymentMethod,
            new OrderAddress(address.FullName, address.Phone, address.Line1, address.Line2, address.City, address.PostalCode, address.Country),
            request.ExpectedTotal,
            request.ClientOrderId,
            request.CouponCode);

        Result<PlacedOrderResponse> result = await handler.HandleAsync(command, cancellationToken);

        if (result.IsFailure)
        {
            return result.Error.ToActionResult();
        }

        var id = new IdResponse(result.Value.Id);

        return result.Value.IsRepeat ? Ok(id) : Created(string.Empty, id);
    }

    // Starts one attempt to pay an online order. Nothing comes from the request but the order's id.
    [MapToApiVersion(1)]
    [HttpPost("{id:guid}/payments")]
    [ProducesResponseType(typeof(PaymentRedirectResponse), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<IActionResult> StartPayment(Guid id, ICommandHandler<StartPaymentCommand, PaymentRedirectResponse> handler, CancellationToken cancellationToken)
    {
        Claim? userIdClaim = User?.FindFirst(ClaimTypes.NameIdentifier);
        if (userIdClaim == null || string.IsNullOrEmpty(userIdClaim.Value))
        {
            return RequestErrors.Unauthenticated.ToActionResult();
        }
        var userId = Guid.Parse(userIdClaim.Value);

        var command = new StartPaymentCommand(userId, id);

        Result<PaymentRedirectResponse> result = await handler.HandleAsync(command, cancellationToken);

        if (result.IsFailure)
        {
            return result.Error.ToActionResult();
        }

        return Ok(result.Value);
    }

    // A POST because the body holds a list. It changes nothing.
    // Anyone can call it, and the item limit is checked after the whole body is read, so the body has a limit too.
    [AllowAnonymous]
    [MapToApiVersion(1)]
    [HttpPost("quote")]
    [RequestSizeLimit(MaxQuoteBodyInBytes)]
    [ProducesResponseType(typeof(OrderQuoteResponse), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status413PayloadTooLarge, "application/problem+json")]
    public async Task<IActionResult> GetOrderQuote([FromBody] GetOrderQuoteRequest request, IQueryHandler<GetOrderQuoteQuery, OrderQuoteResponse> handler, CancellationToken cancellationToken)
    {
        // A coupon needs a signed-in user, so codes can't be tried anonymously. Refused before any lookup:
        // the answer is the same whether the code exists.
        if (request.CouponCode is not null && User.Identity?.IsAuthenticated != true)
        {
            return RequestErrors.Unauthenticated.ToActionResult();
        }

        // The JSON reader accepts null as a list item, whatever the type says. The validator rejects it.
        var items = request.Items.Select(item =>
            item is null ? null! : new OrderQuoteItem(item.ProductId, item.Quantity))
            .ToList();

        var query = new GetOrderQuoteQuery(request.Market, items, request.CouponCode);

        Result<OrderQuoteResponse> result = await handler.HandleAsync(query, cancellationToken);

        if (result.IsFailure)
        {
            return result.Error.ToActionResult();
        }

        return Ok(result.Value);
    }

    [MapToApiVersion(1)]
    [HttpPost("{id:guid}/cancel")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> CancelOrder(Guid id, ICommandHandler<CancelOrderCommand> handler, CancellationToken cancellationToken)
    {
        Claim? userIdClaim = User?.FindFirst(ClaimTypes.NameIdentifier);
        if (userIdClaim == null || string.IsNullOrEmpty(userIdClaim.Value))
        {
            return RequestErrors.Unauthenticated.ToActionResult();
        }
        var userId = Guid.Parse(userIdClaim.Value);

        var command = new CancelOrderCommand(userId, id);

        Result result = await handler.HandleAsync(command, cancellationToken);

        if (result.IsFailure)
        {
            return result.Error.ToActionResult();
        }

        return NoContent();
    }

    [MapToApiVersion(1)]
    [HttpGet]
    [ProducesResponseType(typeof(PagedList<OrderResponse>), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    public async Task<IActionResult> SearchOrders([FromQuery] SearchOrdersRequest request, IQueryHandler<SearchOrdersQuery, PagedList<OrderResponse>> handler, CancellationToken cancellationToken)
    {
        Claim? userIdClaim = User?.FindFirst(ClaimTypes.NameIdentifier);
        if (userIdClaim == null || string.IsNullOrEmpty(userIdClaim.Value))
        {
            return RequestErrors.Unauthenticated.ToActionResult();
        }
        var userId = Guid.Parse(userIdClaim.Value);

        var query = new SearchOrdersQuery(userId, request.Status, request.From?.UtcDateTime, request.To?.UtcDateTime, request.Page, request.PageSize, request.SortColumn, request.SortOrder);

        Result<PagedList<OrderResponse>> result = await handler.HandleAsync(query, cancellationToken);

        if (result.IsFailure)
        {
            return result.Error.ToActionResult();
        }

        return Ok(result.Value);
    }

    [MapToApiVersion(1)]
    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(OrderResponse), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> GetOrder(Guid id, IQueryHandler<GetOrderByIdQuery, OrderResponse> handler, CancellationToken cancellationToken)
    {
        Claim? userIdClaim = User?.FindFirst(ClaimTypes.NameIdentifier);
        if (userIdClaim == null || string.IsNullOrEmpty(userIdClaim.Value))
        {
            return RequestErrors.Unauthenticated.ToActionResult();
        }
        var userId = Guid.Parse(userIdClaim.Value);

        var query = new GetOrderByIdQuery(userId, User!.IsInRole(Roles.Admin), id);

        Result<OrderResponse> result = await handler.HandleAsync(query, cancellationToken);

        if (result.IsFailure)
        {
            return result.Error.ToActionResult();
        }

        return Ok(result.Value);
    }
}
