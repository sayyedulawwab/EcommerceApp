using Ecommerce.Application.Abstractions.Paging;
using Asp.Versioning;
using Ecommerce.Application.Abstractions.Auth;
using Ecommerce.API.Extensions;
using Ecommerce.API.Infrastructure;
using Ecommerce.Application.Abstractions.Messaging;
using Ecommerce.Application.Products;
using Ecommerce.Application.Products.AddProduct;
using Ecommerce.Application.Products.AddProductImage;
using Ecommerce.Application.Products.DeleteProduct;
using Ecommerce.Application.Products.DeleteProductImage;
using Ecommerce.Application.Products.EditProduct;
using Ecommerce.Application.Products.GetProductById;
using Ecommerce.Application.Products.GetProductFilters;
using Ecommerce.Application.Products.SearchProduct;
using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Products;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Ecommerce.API.Controllers.Products;
[Route("api/v{v:apiVersion}/products")]
[ApiController]
[Authorize]
public class ProductsController() : ControllerBase
{
    // Room for the multipart boundaries and part headers around the file.
    private const int MultipartOverhead = 64 * 1024;

    [MapToApiVersion(1)]
    [Authorize(Roles = Roles.Admin)]
    [HttpPost]
    [ProducesResponseType(typeof(IdResponse), StatusCodes.Status201Created, "application/json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> AddProduct(AddProductRequest request, ICommandHandler<AddProductCommand, Guid> handler, CancellationToken cancellationToken)
    {
        var command = new AddProductCommand(request.Name, request.Description, request.PriceBdt, request.PriceUsd, request.Quantity, request.CategoryId, ToSpecificationItems(request.Specifications));

        Result<Guid> result = await handler.HandleAsync(command, cancellationToken);

        if (result.IsFailure)
        {
            return result.Error.ToActionResult();
        }

        return Created(string.Empty, new IdResponse(result.Value));
    }

    [AllowAnonymous]
    [MapToApiVersion(1)]
    [HttpGet("{id}")]
    [ProducesResponseType(typeof(ProductDetailResponse), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> GetProduct(Guid id, IQueryHandler<GetProductByIdQuery, ProductDetailResponse> handler, CancellationToken cancellationToken)
    {
        var query = new GetProductByIdQuery(id);

        Result<ProductDetailResponse> result = await handler.HandleAsync(query, cancellationToken);

        if (result.IsFailure)
        {
            return result.Error.ToActionResult();
        }

        return Ok(result.Value);
    }

    [AllowAnonymous]
    [MapToApiVersion(1)]
    [HttpGet]
    [ProducesResponseType(typeof(PagedList<ProductResponse>), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> SearchProduct([FromQuery] SearchProductRequest request, IQueryHandler<SearchProductQuery, PagedList<ProductResponse>> handler, CancellationToken cancellationToken)
    {
        var query = new SearchProductQuery(request.CategoryId, request.MinPrice, request.MaxPrice, request.Keyword, request.Page ?? 0, request.PageSize ?? 0, request.SortColumn, request.SortOrder, request.Market, request.Spec);

        Result<PagedList<ProductResponse>> result = await handler.HandleAsync(query, cancellationToken);

        if (result.IsFailure)
        {
            return result.Error.ToActionResult();
        }

        return Ok(result.Value);
    }

    // The literal segment wins over {id}, so "filters" is never read as a product ID.
    [AllowAnonymous]
    [MapToApiVersion(1)]
    [HttpGet("filters")]
    [ProducesResponseType(typeof(IReadOnlyList<ProductFilterResponse>), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> GetProductFilters([FromQuery] GetProductFiltersRequest request, IQueryHandler<GetProductFiltersQuery, IReadOnlyList<ProductFilterResponse>> handler, CancellationToken cancellationToken)
    {
        var query = new GetProductFiltersQuery(request.CategoryId, request.Market);

        Result<IReadOnlyList<ProductFilterResponse>> result = await handler.HandleAsync(query, cancellationToken);

        if (result.IsFailure)
        {
            return result.Error.ToActionResult();
        }

        return Ok(result.Value);
    }

    [MapToApiVersion(1)]
    [Authorize(Roles = Roles.Admin)]
    [HttpPut("{id}")]
    [ProducesResponseType(typeof(IdResponse), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> EditProduct(Guid id, EditProductRequest request, ICommandHandler<EditProductCommand, Guid> handler, CancellationToken cancellationToken)
    {
        var command = new EditProductCommand(id, request.Name, request.Description, request.PriceBdt, request.PriceUsd, request.Quantity, request.ExpectedQuantity, request.CategoryId, ToSpecificationItems(request.Specifications));

        Result<Guid> result = await handler.HandleAsync(command, cancellationToken);

        if (result.IsFailure)
        {
            return result.Error.ToActionResult();
        }

        return Ok(new IdResponse(result.Value));
    }

    [MapToApiVersion(1)]
    [Authorize(Roles = Roles.Admin)]
    [HttpDelete("{id}")]
    [ProducesResponseType(typeof(IdResponse), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> DeleteProduct(Guid id, ICommandHandler<DeleteProductCommand, Guid> handler, CancellationToken cancellationToken)
    {
        var command = new DeleteProductCommand(id);

        Result<Guid> result = await handler.HandleAsync(command, cancellationToken);

        if (result.IsFailure)
        {
            return result.Error.ToActionResult();
        }

        return Ok(new IdResponse(result.Value));
    }

    [MapToApiVersion(1)]
    [Authorize(Roles = Roles.Admin)]
    [HttpPost("{id}/images")]
    // Refused before the body is stored. A file between its own limit and this one gets ProductImage.TooLarge.
    [RequestSizeLimit(ProductImage.MaxSizeInBytes + MultipartOverhead)]
    [ReadFormBeforeBinding]
    [ProducesResponseType(typeof(ProductImageResponse), StatusCodes.Status201Created, "application/json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status413PayloadTooLarge, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<IActionResult> AddProductImage(Guid id, IFormFile file, ICommandHandler<AddProductImageCommand, Guid> handler, CancellationToken cancellationToken)
    {
        await using Stream content = file.OpenReadStream();

        var command = new AddProductImageCommand(id, content);

        Result<Guid> result = await handler.HandleAsync(command, cancellationToken);

        if (result.IsFailure)
        {
            return result.Error.ToActionResult();
        }

        return Created(string.Empty, new ProductImageResponse { Id = result.Value });
    }

    [MapToApiVersion(1)]
    [Authorize(Roles = Roles.Admin)]
    [HttpDelete("{id}/images/{imageId}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(ApiProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> DeleteProductImage(Guid id, Guid imageId, ICommandHandler<DeleteProductImageCommand> handler, CancellationToken cancellationToken)
    {
        var command = new DeleteProductImageCommand(id, imageId);

        Result result = await handler.HandleAsync(command, cancellationToken);

        if (result.IsFailure)
        {
            return result.Error.ToActionResult();
        }

        return NoContent();
    }

    // The JSON reader accepts null as a list item, whatever the type says. The validator rejects it.
    private static List<ProductSpecificationItem>? ToSpecificationItems(List<ProductSpecificationRequest>? specifications)
    {
        return specifications?.Select(item => item is null ? null! : new ProductSpecificationItem(item.Name, item.Value)).ToList();
    }
}
