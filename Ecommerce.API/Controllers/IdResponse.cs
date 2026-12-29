namespace Ecommerce.API.Controllers;

// The body of a create, an edit or a delete: { "id": "..." }.
public sealed record IdResponse(Guid Id);
