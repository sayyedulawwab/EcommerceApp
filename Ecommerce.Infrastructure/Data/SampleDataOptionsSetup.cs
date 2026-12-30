using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace Ecommerce.Infrastructure.Data;

internal sealed class SampleDataOptionsSetup(IConfiguration configuration) : IConfigureOptions<SampleDataOptions>
{
    private const string SectionName = "SampleData";

    public void Configure(SampleDataOptions options)
    {
        configuration.GetSection(SectionName).Bind(options);
    }
}
