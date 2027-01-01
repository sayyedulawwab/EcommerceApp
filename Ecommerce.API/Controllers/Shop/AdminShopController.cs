using Asp.Versioning;
using Ecommerce.API.Extensions;
using Ecommerce.API.Infrastructure;
using Ecommerce.Application.Abstractions.Auth;
using Ecommerce.Application.Abstractions.Messaging;
using Ecommerce.Application.Shop;
using Ecommerce.Application.Shop.AddShopImage;
using Ecommerce.Application.Shop.EditShopContent;
using Ecommerce.Domain.Abstractions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Ecommerce.API.Controllers.Shop;
[Route("api/v{v:apiVersion}/admin/shop")]
[ApiController]
[Authorize(Roles = Roles.Admin)]
public class AdminShopController() : ControllerBase
{
    [MapToApiVersion(1)]
    [HttpPut("content")]
    [ProducesResponseType(typeof(IdResponse), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> EditShopContent(EditShopContentRequest request, ICommandHandler<EditShopContentCommand, Guid> handler, CancellationToken cancellationToken)
    {
        var command = new EditShopContentCommand(request.Name, request.Headline, request.FooterText, request.AboutPage, request.DeliveryPage, request.ReturnsPage, request.Version, ToItem(request.OpeningPicture));

        Result<Guid> result = await handler.HandleAsync(command, cancellationToken);

        if (result.IsFailure)
        {
            return result.Error.ToActionResult();
        }

        return Ok(new IdResponse(result.Value));
    }

    [MapToApiVersion(1)]
    [HttpPost("content/images")]
    [RequestSizeLimit(ImageResultExtensions.UploadBodyLimit)]
    [ReadFormBeforeBinding]
    [ProducesResponseType(typeof(ShopImageResponse), StatusCodes.Status201Created, "application/json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status413PayloadTooLarge, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<IActionResult> AddShopImage(IFormFile file, ICommandHandler<AddShopImageCommand, Guid> handler, CancellationToken cancellationToken)
    {
        await using Stream content = file.OpenReadStream();

        var command = new AddShopImageCommand(content);

        Result<Guid> result = await handler.HandleAsync(command, cancellationToken);

        if (result.IsFailure)
        {
            return result.Error.ToActionResult();
        }

        return Created(string.Empty, new ShopImageResponse { Id = result.Value });
    }

    // The JSON reader accepts null as a list item, whatever the type says. The validator rejects it.
    private static OpeningPictureItem? ToItem(EditOpeningPictureRequest? picture)
    {
        return picture is null
            ? null
            : new OpeningPictureItem(
                picture.ImageId,
                picture.PhoneImageId,
                picture.Tags?.Select(tag => tag is null ? null! : new PriceTagItem(tag.ProductId, tag.X, tag.Y, tag.PhoneX, tag.PhoneY)).ToList()!);
    }
}
