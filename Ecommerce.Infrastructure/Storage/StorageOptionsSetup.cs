using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace Ecommerce.Infrastructure.Storage;
internal sealed class StorageOptionsSetup(IConfiguration configuration) : IConfigureOptions<StorageOptions>
{
    private const string SectionName = "Storage";

    public void Configure(StorageOptions options)
    {
        configuration.GetSection(SectionName).Bind(options);
    }
}
