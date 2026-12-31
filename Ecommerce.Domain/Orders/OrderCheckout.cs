using Ecommerce.Domain.Shared;

namespace Ecommerce.Domain.Orders;

// What the customer chose at checkout. ExpectedTotal is the total they were shown.
public sealed record OrderCheckout(Market Market, PaymentMethod PaymentMethod, Address Address, decimal DeliveryFee, decimal ExpectedTotal);
