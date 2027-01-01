namespace Ecommerce.Domain.Payments;

public record PaymentId(Guid Value)
{
    public static PaymentId New() => new(Guid.CreateVersion7());
}
