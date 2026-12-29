using Ecommerce.API.Extensions;
using Ecommerce.Domain.Abstractions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Ecommerce.API.Infrastructure;

/// <summary>
/// The 400 for a request that can't be bound, in the same shape as a validation error. Only the field
/// names come from model binding: its messages can hold .NET type names and parser positions.
/// </summary>
internal static class InvalidModelStateResponse
{
    private const string InvalidField = "The value is missing or not valid";

    public static IActionResult Create(ActionContext context)
    {
        string? bodyParameter = context.ActionDescriptor.Parameters
            .FirstOrDefault(parameter => parameter.BindingInfo?.BindingSource == BindingSource.Body)?.Name;

        List<Error> errors = [.. context.ModelState
            // When the body can't be read, MVC adds a second error that says the body parameter is required.
            .Where(entry => entry.Value?.ValidationState == ModelValidationState.Invalid && entry.Key != bodyParameter)
            .Select(entry => ToError(entry.Key))
            .Distinct()];

        if (errors.Count == 0)
        {
            errors.Add(RequestErrors.InvalidBody);
        }

        return new ValidationError(errors).ToActionResult();
    }

    // Keys are "Name" or "id" from binding and validation, and "$.orderItems[0].quantity" from the JSON
    // parser. "" and "$" point at no field.
    private static Error ToError(string key)
    {
        string path = key.StartsWith('$') ? key[1..].TrimStart('.') : key;

        if (path.Length == 0 || path.StartsWith('['))
        {
            return RequestErrors.InvalidBody;
        }

        // The same form as the field names of validation errors: OrderItems[0].Quantity.
        string field = string.Join('.', path.Split('.').Select(Capitalize));

        return Error.BadRequest(field, InvalidField);
    }

    private static string Capitalize(string segment)
    {
        return segment.Length == 0 ? segment : char.ToUpperInvariant(segment[0]) + segment[1..];
    }
}
