using Ecommerce.Domain.Shared;
using FluentValidation;

namespace Ecommerce.Application.Abstractions.Storage;

internal static class ImageValidationRules
{
    // The size limit is not here: a file over it is a 413, not a validation error.
    public static void ValidImageFile<T>(this IRuleBuilderInitial<T, Stream> file)
    {
        file.Cascade(CascadeMode.Stop)
            .NotNull()
            .Must(content => content.Length > 0).WithMessage("The file is empty")
            .Must(content => ImageType.Detect(content).IsSuccess).WithMessage(ImageType.Unsupported.Description);
    }
}
