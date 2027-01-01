using Ecommerce.Application.Payments;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace Ecommerce.Infrastructure.Payments;

internal sealed class OnlinePaymentOptionsSetup(IConfiguration configuration) : IConfigureOptions<OnlinePaymentOptions>
{
    public void Configure(OnlinePaymentOptions options)
    {
        configuration.GetSection(OnlinePaymentOptions.SectionName).Bind(options);
    }
}
