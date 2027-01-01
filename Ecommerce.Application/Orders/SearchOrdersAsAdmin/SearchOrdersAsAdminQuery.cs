using Ecommerce.Application.Abstractions.Messaging;
using Ecommerce.Application.Abstractions.Paging;

namespace Ecommerce.Application.Orders.SearchOrdersAsAdmin;

// Searches all customers' orders. Status, Paid and NeedsAttention are optional filters, and combine.
public record SearchOrdersAsAdminQuery(
    string? Status,
    bool? Paid,
    bool? NeedsAttention,
    int Page,
    int PageSize) : IQuery<PagedList<OrderResponse>>;
