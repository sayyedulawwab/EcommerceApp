using Ecommerce.Application.Categories.DeleteCategory;
using Ecommerce.Application.Coupons.DeleteCoupon;
using Ecommerce.Application.Orders.CancelOrder;
using Ecommerce.Application.Orders.CancelOrderAsAdmin;
using Ecommerce.Application.Orders.DeliverOrder;
using Ecommerce.Application.Orders.ExpireOrder;
using Ecommerce.Application.Orders.GetOrderById;
using Ecommerce.Application.Orders.PackOrder;
using Ecommerce.Application.Orders.ShipOrder;
using Ecommerce.Application.Payments.StartPayment;
using Ecommerce.Application.Products.DeleteProduct;
using FluentValidation.Results;

namespace Ecommerce.Application.UnitTests;

// The validators whose only rule is that the ids are not empty.
public class IdValidatorTests
{
    [Fact]
    public void DeleteCategory_Should_ReturnError_WhenIdIsEmpty()
    {
        ValidationResult result = new DeleteCategoryCommandValidator().Validate(new DeleteCategoryCommand(Guid.Empty));

        ValidationAssert.HasSingleError(result, nameof(DeleteCategoryCommand.Id));
    }

    [Fact]
    public void DeleteCategory_Should_ReturnNoErrors_WhenIdIsSet()
    {
        ValidationResult result = new DeleteCategoryCommandValidator().Validate(new DeleteCategoryCommand(Guid.CreateVersion7()));

        Assert.True(result.IsValid);
    }

    [Fact]
    public void DeleteProduct_Should_ReturnError_WhenIdIsEmpty()
    {
        ValidationResult result = new DeleteProductCommandValidator().Validate(new DeleteProductCommand(Guid.Empty));

        ValidationAssert.HasSingleError(result, nameof(DeleteProductCommand.Id));
    }

    [Fact]
    public void DeleteCoupon_Should_ReturnError_WhenIdIsEmpty()
    {
        ValidationResult result = new DeleteCouponCommandValidator().Validate(new DeleteCouponCommand(Guid.Empty));

        ValidationAssert.HasSingleError(result, nameof(DeleteCouponCommand.Id));
    }

    [Fact]
    public void CancelOrder_Should_ReturnError_WhenOrderIdIsEmpty()
    {
        ValidationResult result = new CancelOrderCommandValidator().Validate(new CancelOrderCommand(Guid.CreateVersion7(), Guid.Empty));

        ValidationAssert.HasSingleError(result, "Id");
    }

    [Fact]
    public void CancelOrder_Should_ReturnError_WhenUserIdIsEmpty()
    {
        ValidationResult result = new CancelOrderCommandValidator().Validate(new CancelOrderCommand(Guid.Empty, Guid.CreateVersion7()));

        ValidationAssert.HasSingleError(result, nameof(CancelOrderCommand.UserId));
    }

    [Fact]
    public void CancelOrderAsAdmin_Should_ReturnError_WhenIdIsEmpty()
    {
        ValidationResult result = new CancelOrderAsAdminCommandValidator().Validate(new CancelOrderAsAdminCommand(Guid.Empty));

        ValidationAssert.HasSingleError(result, "Id");
    }

    [Fact]
    public void ExpireOrder_Should_ReturnError_WhenOrderIdIsEmpty()
    {
        ValidationResult result = new ExpireOrderCommandValidator().Validate(new ExpireOrderCommand(Guid.Empty));

        ValidationAssert.HasSingleError(result, nameof(ExpireOrderCommand.OrderId));
    }

    [Fact]
    public void GetOrderById_Should_ReturnError_WhenIdIsEmpty()
    {
        ValidationResult result = new GetOrderByIdQueryValidator().Validate(new GetOrderByIdQuery(Guid.CreateVersion7(), false, Guid.Empty));

        ValidationAssert.HasSingleError(result, "Id");
    }

    [Fact]
    public void GetOrderById_Should_ReturnError_WhenUserIdIsEmpty()
    {
        ValidationResult result = new GetOrderByIdQueryValidator().Validate(new GetOrderByIdQuery(Guid.Empty, false, Guid.CreateVersion7()));

        ValidationAssert.HasSingleError(result, nameof(GetOrderByIdQuery.UserId));
    }

    [Fact]
    public void PackOrder_Should_ReturnError_WhenIdIsEmpty()
    {
        ValidationResult result = new PackOrderCommandValidator().Validate(new PackOrderCommand(Guid.Empty));

        ValidationAssert.HasSingleError(result, "Id");
    }

    [Fact]
    public void ShipOrder_Should_ReturnError_WhenIdIsEmpty()
    {
        ValidationResult result = new ShipOrderCommandValidator().Validate(new ShipOrderCommand(Guid.Empty));

        ValidationAssert.HasSingleError(result, "Id");
    }

    [Fact]
    public void DeliverOrder_Should_ReturnError_WhenIdIsEmpty()
    {
        ValidationResult result = new DeliverOrderCommandValidator().Validate(new DeliverOrderCommand(Guid.Empty));

        ValidationAssert.HasSingleError(result, "Id");
    }

    [Fact]
    public void StartPayment_Should_ReturnError_WhenOrderIdIsEmpty()
    {
        ValidationResult result = new StartPaymentCommandValidator().Validate(new StartPaymentCommand(Guid.CreateVersion7(), Guid.Empty));

        ValidationAssert.HasSingleError(result, "Id");
    }

    [Fact]
    public void StartPayment_Should_ReturnError_WhenUserIdIsEmpty()
    {
        ValidationResult result = new StartPaymentCommandValidator().Validate(new StartPaymentCommand(Guid.Empty, Guid.CreateVersion7()));

        ValidationAssert.HasSingleError(result, nameof(StartPaymentCommand.UserId));
    }
}
