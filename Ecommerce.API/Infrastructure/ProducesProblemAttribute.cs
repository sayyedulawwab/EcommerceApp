using Microsoft.AspNetCore.Mvc;

namespace Ecommerce.API.Infrastructure;

/// <summary>
/// Declares an error status of an action, or of every action in a controller, for the OpenAPI document.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
internal sealed class ProducesProblemAttribute(int statusCode)
    : ProducesResponseTypeAttribute(typeof(ApiProblemDetails), statusCode, "application/problem+json");
