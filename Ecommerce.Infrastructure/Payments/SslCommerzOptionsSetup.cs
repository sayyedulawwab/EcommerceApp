using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace Ecommerce.Infrastructure.Payments;

internal sealed class SslCommerzOptionsSetup(IConfiguration configuration) : IConfigureOptions<SslCommerzOptions>
{
    public void Configure(SslCommerzOptions options)
    {
        configuration.GetSection(SslCommerzOptions.SectionName).Bind(options);
    }
}
