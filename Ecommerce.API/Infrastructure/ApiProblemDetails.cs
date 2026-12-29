using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;

namespace Ecommerce.API.Infrastructure;

/// <summary>
/// The body of every error response. The API writes this type and the OpenAPI document describes it,
/// so the two can't drift apart.
/// </summary>
public sealed class ApiProblemDetails : ProblemDetails
{
    // The stable error name a client can match on.
    public required string Code { get; init; }

    // One entry per invalid field. Left out of the body for every other kind of error.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<ApiFieldError>? Errors { get; init; }
}

public sealed record ApiFieldError(string Code, string Detail);
