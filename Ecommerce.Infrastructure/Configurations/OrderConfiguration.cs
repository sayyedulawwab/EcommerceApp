using Ecommerce.Domain.Coupons;
using Ecommerce.Domain.Orders;
using Ecommerce.Domain.Shared;
using Ecommerce.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Ecommerce.Infrastructure.Configurations;
internal sealed class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    public void Configure(EntityTypeBuilder<Order> builder)
    {
        builder.ToTable("orders");

        builder.HasKey(order => order.Id);

        builder.Property(order => order.Id)
               .HasConversion(orderId => orderId.Value, value => new OrderId(value));

        builder.Property(order => order.Status);

        // A second cancel that read the same order at the same time fails instead of giving the stock back twice.
        builder.Property<uint>("Version")
               .HasColumnName("xmin")
               .HasColumnType("xid")
               .IsRowVersion();

        builder.OwnsOne(order => order.Discount, discountBuilder =>
        {
            discountBuilder.Property(money => money.Amount)
                           .HasColumnType("decimal(18, 2)");

            discountBuilder.Property(money => money.Currency)
                           .HasConversion(currency => currency.Code, code => Currency.FromCode(code).Value);
        });

        builder.Property(order => order.CouponId)
               .HasConversion(couponId => couponId!.Value, value => new CouponId(value));

        builder.HasOne<Coupon>()
               .WithMany()
               .HasForeignKey(order => order.CouponId)
               .OnDelete(DeleteBehavior.Restrict);

        builder.OwnsOne(order => order.TotalPrice, priceBuilder =>
        {
            priceBuilder.Property(money => money.Amount)
                        .HasColumnType("decimal(18, 2)");

            priceBuilder.Property(money => money.Currency)
                        .HasConversion(currency => currency.Code, code => Currency.FromCode(code).Value)
                        .HasDefaultValue(Currency.Bdt);

        });

        // The new release must run beside the old one, which inserts orders without these columns:
        // each is nullable or has a default.
        builder.Property(order => order.Market)
               .HasConversion(market => market!.Name, name => Market.FromName(name).Value)
               .HasMaxLength(20);

        builder.Property(order => order.PaymentMethod)
               .HasDefaultValue(PaymentMethod.CashOnDelivery)
               .HasSentinel(PaymentMethod.CashOnDelivery);

        builder.Property(order => order.DeliveryFee)
               .HasColumnType("decimal(18, 2)")
               .HasDefaultValue(0m);

        // No address at all (all columns null) reads as a null ShippingAddress.
        builder.OwnsOne(order => order.ShippingAddress, address =>
        {
            address.Property(a => a.FullName).HasMaxLength(Address.FullNameMaxLength);
            address.Property(a => a.Phone).HasMaxLength(Address.PhoneMaxLength);
            address.Property(a => a.Line1).HasMaxLength(Address.LineMaxLength);
            address.Property(a => a.Line2).HasMaxLength(Address.LineMaxLength);
            address.Property(a => a.City).HasMaxLength(Address.CityMaxLength);
            address.Property(a => a.PostalCode).HasMaxLength(Address.PostalCodeMaxLength);
            address.Property(a => a.Country).HasMaxLength(Address.CountryLength);
        });

        builder.Property(order => order.CreatedOnUtc);
        builder.Property(order => order.PaidOnUtc);
        builder.Property(order => order.PackedOnUtc);
        builder.Property(order => order.ShippedOnUtc);
        builder.Property(order => order.DeliveredOnUtc);
        builder.Property(order => order.CancelledOnUtc);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(order => order.UserId);

        // Of two requests that send the same order at once, one can't save. PostgreSQL treats nulls as
        // different from each other, so orders without a client order id don't collide.
        builder.HasIndex(order => new { order.UserId, order.ClientOrderId })
            .IsUnique();

    }
}
