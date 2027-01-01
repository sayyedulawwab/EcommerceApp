using System.Linq.Expressions;
using Ecommerce.Application.Abstractions.Data;
using Ecommerce.Application.Abstractions.Messaging;
using Ecommerce.Application.Abstractions.Paging;
using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Orders;
using Ecommerce.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace Ecommerce.Application.Orders.SearchOrders;
internal sealed class SearchOrdersQueryHandler(IApplicationDbContext dbContext)
    : IQueryHandler<SearchOrdersQuery, PagedList<OrderResponse>>
{
    public async Task<Result<PagedList<OrderResponse>>> HandleAsync(SearchOrdersQuery request, CancellationToken cancellationToken)
    {
        // Customers see only their own orders.
        IQueryable<Order> query = dbContext.Orders
            .Where(order => order.UserId == new UserId(request.UserId));

        if (request.Status is not null)
        {
            OrderStatus status = Enum.Parse<OrderStatus>(request.Status, ignoreCase: true);
            query = query.Where(order => order.Status == status);
        }

        if (request.FromUtc is not null)
        {
            query = query.Where(order => order.CreatedOnUtc >= request.FromUtc);
        }

        if (request.ToUtc is not null)
        {
            query = query.Where(order => order.CreatedOnUtc <= request.ToUtc);
        }

        int totalCount = await query.CountAsync(cancellationToken);

        // Newest first by default. The ID breaks ties, so a page never repeats or skips an order.
        Expression<Func<Order, object>> sortKey = string.Equals(request.SortColumn, "TotalPrice", StringComparison.OrdinalIgnoreCase)
            ? order => order.TotalPrice.Amount
            : order => order.CreatedOnUtc;

        IOrderedQueryable<Order> sorted = request.SortOrder == "asc"
            ? query.OrderBy(sortKey)
            : query.OrderByDescending(sortKey);

        IQueryable<Order> page = sorted
            .ThenBy(order => order.Id)
            .Skip((request.Page - 1) * request.PageSize)
            .Take(request.PageSize);

        List<OrderResponse> items = await OrderResponseData.LoadAsync(dbContext, page, forAdmin: false, cancellationToken);

        return PagedList<OrderResponse>.Create(items, request.Page, request.PageSize, totalCount);
    }
}
