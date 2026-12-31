namespace Ecommerce.Application.Abstractions.Storage;

/// <summary>
/// A file opened for reading. Disposing it closes <see cref="Content"/>.
/// </summary>
public sealed record StoredFile(Stream Content, string ContentType) : IAsyncDisposable
{
    public ValueTask DisposeAsync()
    {
        return Content.DisposeAsync();
    }
}
