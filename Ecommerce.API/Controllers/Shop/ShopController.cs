using Asp.Versioning;
using Ecommerce.API.Extensions;
using Ecommerce.Application.Abstractions.Messaging;
using Ecommerce.Application.Shop.GetShopContent;
using Ecommerce.Application.Shop.GetShopSettings;
using Ecommerce.Domain.Abstractions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Ecommerce.API.Controllers.Shop;
[Route("api/v{v:apiVersion}/shop")]
[ApiController]
[Authorize]
public class ShopController() : ControllerBase
{
    [AllowAnonymous]
    [MapToApiVersion(1)]
    [HttpGet("settings")]
    [ProducesResponseType(typeof(IReadOnlyList<MarketSettingsResponse>), StatusCodes.Status200OK, "application/json")]
    public async Task<IActionResult> GetShopSettings(IQueryHandler<GetShopSettingsQuery, IReadOnlyList<MarketSettingsResponse>> handler, CancellationToken cancellationToken)
    {
        var query = new GetShopSettingsQuery();

        Result<IReadOnlyList<MarketSettingsResponse>> result = await handler.HandleAsync(query, cancellationToken);

        if (result.IsFailure)
        {
            return result.Error.ToActionResult();
        }

        return Ok(result.Value);
    }

    [AllowAnonymous]
    [MapToApiVersion(1)]
    [HttpGet("content")]
    [ProducesResponseType(typeof(ShopContentResponse), StatusCodes.Status200OK, "application/json")]
    public async Task<IActionResult> GetShopContent(IQueryHandler<GetShopContentQuery, ShopContentResponse> handler, CancellationToken cancellationToken)
    {
        var query = new GetShopContentQuery();

        Result<ShopContentResponse> result = await handler.HandleAsync(query, cancellationToken);

        if (result.IsFailure)
        {
            return result.Error.ToActionResult();
        }

        return Ok(result.Value);
    }
}
