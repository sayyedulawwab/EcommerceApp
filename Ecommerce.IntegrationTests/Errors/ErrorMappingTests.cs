using System.Net;
using Ecommerce.API.Extensions;
using Ecommerce.API.Infrastructure;
using Ecommerce.Domain.Abstractions;

namespace Ecommerce.IntegrationTests.Errors;

public sealed class ErrorMappingTests
{
    [Theory]
    [InlineData(HttpStatusCode.RequestEntityTooLarge, 413, "Content Too Large")]
    [InlineData(HttpStatusCode.ServiceUnavailable, 503, "Service Unavailable")]
    public void ToProblemDetails_ShouldKeepTheStatus_WhenTheErrorUsesIt(HttpStatusCode code, int status, string title)
    {
        // Arrange
        var error = new Error("Test.Failure", "Something went wrong", code);

        // Act
        ApiProblemDetails problem = error.ToProblemDetails();

        // Assert
        Assert.Equal(status, problem.Status);
        Assert.Equal(title, problem.Title);
        Assert.Equal("Test.Failure", problem.Code);
        Assert.Null(problem.Errors);
    }
}
