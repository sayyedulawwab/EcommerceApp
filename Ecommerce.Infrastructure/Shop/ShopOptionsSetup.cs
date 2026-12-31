using Ecommerce.Application.Shop;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace Ecommerce.Infrastructure.Shop;
internal sealed class ShopOptionsSetup(IConfiguration configuration) : IConfigureOptions<ShopOptions>
{
    public void Configure(ShopOptions options)
    {
        configuration.GetSection(ShopOptions.SectionName).Bind(options);
    }
}
