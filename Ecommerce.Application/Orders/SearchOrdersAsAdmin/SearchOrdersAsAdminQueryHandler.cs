using Ecommerce.Application.Abstractions.Data;
using Ecommerce.Application.Abstractions.Messaging;
using Ecommerce.Application.Abstractions.Paging;
using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Orders;
using Ecommerce.Domain.Payments;
using Microsoft.EntityFrameworkCore;

namespace Ecommerce.Application.Orders.SearchOrdersAsAdmin;
internal sealed class SearchOrdersAsAdminQueryHandler(IApplicationDbContext dbContext)
    : IQueryHandler<SearchOrdersAsAdminQuery, PagedList<OrderResponse>>
{
    public async Task<Result<PagedList<OrderResponse>>> HandleAsync(SearchOrdersAsAdminQuery request, CancellationToken cancellationToken)
    {
        IQueryable<Order> query = dbContext.Orders;

        if (request.Status is not null)
        {
            OrderStatus status = Enum.Parse<OrderStatus>(request.Status, ignoreCase: true);
            query = query.Where(order => order.Status == status);
        }

        if (request.Paid is { } paid)
        {
            query = paid
                ? query.Where(order => order.PaidOnUtc != null)
                : query.Where(order => order.PaidOnUtc == null);
        }

        // An order needs attention when at least one of its payments does.
        if (request.NeedsAttention is { } needsAttention)
        {
            query = needsAttention
                ? query.Where(order => dbContext.Payments.Any(payment => payment.OrderId == order.Id && payment.Status == PaymentStatus.NeedsAttention))
                : query.Where(order => !dbContext.Payments.Any(payment => payment.OrderId == order.Id && payment.Status == PaymentStatus.NeedsAttention));
        }

        int totalCount = await query.CountAsync(cancellationToken);

        // Newest first. The ID breaks ties, so a page never repeats or skips an order.
        IQueryable<Order> page = query
            .OrderByDescending(order => order.CreatedOnUtc)
            .ThenBy(order => order.Id)
            .Skip((request.Page - 1) * request.PageSize)
            .Take(request.PageSize);

        List<OrderResponse> items = await OrderResponseData.LoadAsync(dbContext, page, forAdmin: true, cancellationToken);

        return PagedList<OrderResponse>.Create(items, request.Page, request.PageSize, totalCount);
    }
}
