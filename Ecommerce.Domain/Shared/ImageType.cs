using System.Net;
using Ecommerce.Domain.Abstractions;

namespace Ecommerce.Domain.Shared;

// The kinds of picture the shop accepts. A file's kind comes from its first bytes only: its name and the
// content type a client sends can say anything.
public record ImageType
{
    // The most a picture's file can be, whatever it is a picture of.
    public const int MaxSizeInBytes = 5 * 1024 * 1024;

    public static readonly Error Unsupported = new("ImageType.Unsupported", "The file must be a JPEG, PNG or WebP image", HttpStatusCode.BadRequest);

    public static readonly ImageType Jpeg = new("image/jpeg");
    public static readonly ImageType Png = new("image/png");
    public static readonly ImageType Webp = new("image/webp");

    // WebP needs the most: "RIFF", four bytes of length, "WEBP".
    private const int HeaderLength = 12;

    private ImageType(string contentType)
    {
        ContentType = contentType;
    }

    public string ContentType { get; }

    public static readonly IReadOnlyCollection<ImageType> All = [Jpeg, Png, Webp];

    public static Result<ImageType> FromContentType(string? contentType)
    {
        ImageType? type = All.FirstOrDefault(candidate => candidate.ContentType == contentType);

        return type is null ? Result.Failure<ImageType>(Unsupported) : type;
    }

    // Reads the start of a seekable stream and leaves the stream at its beginning.
    public static Result<ImageType> Detect(Stream content)
    {
        Span<byte> header = stackalloc byte[HeaderLength];

        content.Position = 0;
        int length = content.ReadAtLeast(header, HeaderLength, throwOnEndOfStream: false);
        content.Position = 0;

        ReadOnlySpan<byte> start = header[..length];

        if (start.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]))
        {
            return Jpeg;
        }

        if (start.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]))
        {
            return Png;
        }

        if (start.Length == HeaderLength && start[..4].SequenceEqual("RIFF"u8) && start[8..].SequenceEqual("WEBP"u8))
        {
            return Webp;
        }

        return Result.Failure<ImageType>(Unsupported);
    }
}
