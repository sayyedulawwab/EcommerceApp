using Asp.Versioning;
using Ecommerce.API.Extensions;
using Ecommerce.API.Infrastructure;
using Ecommerce.Application.Abstractions.Messaging;
using Ecommerce.Application.Abstractions.Storage;
using Ecommerce.Application.Products.GetProductImage;
using Ecommerce.Domain.Abstractions;
using Microsoft.AspNetCore.Mvc;

namespace Ecommerce.API.Controllers.Products;

// The pictures' own addresses, which the product responses hand out. Anyone can read them.
[Route("api/v{v:apiVersion}/product-images")]
[ApiController]
public class ProductImagesController() : ControllerBase
{
    [MapToApiVersion(1)]
    [HttpGet("{imageId}")]
    [ProducesResponseType(typeof(Stream), StatusCodes.Status200OK, "image/jpeg", "image/png", "image/webp")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<IActionResult> GetProductImage(Guid imageId, IQueryHandler<GetProductImageQuery, StoredFile> handler, CancellationToken cancellationToken)
    {
        var query = new GetProductImageQuery(imageId);

        Result<StoredFile> result = await handler.HandleAsync(query, cancellationToken);

        if (result.IsFailure)
        {
            return result.Error.ToActionResult();
        }

        return this.ImageFile(result.Value);
    }
}
