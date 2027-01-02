using Ecommerce.Domain.Orders;
using Ecommerce.Domain.Payments;
using Ecommerce.Domain.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Ecommerce.Infrastructure.Configurations;

internal sealed class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder.ToTable("payments");

        builder.HasKey(payment => payment.Id);

        builder.Property(payment => payment.Id)
               .HasConversion(paymentId => paymentId.Value, value => new PaymentId(value));

        builder.Property(payment => payment.OrderId)
               .HasConversion(orderId => orderId.Value, value => new OrderId(value));

        builder.Property(payment => payment.Method);
        builder.Property(payment => payment.Status);
        builder.Property(payment => payment.AttentionReason);

        builder.OwnsOne(payment => payment.Amount, amountBuilder =>
        {
            amountBuilder.Property(money => money.Amount)
                         .HasColumnName("amount")
                         .HasColumnType("decimal(18, 2)");

            amountBuilder.Property(money => money.Currency)
                         .HasColumnName("currency")
                         .HasConversion(currency => currency.Code, code => Currency.FromCode(code).Value);
        });

        builder.Navigation(payment => payment.Amount).IsRequired();

        builder.Property(payment => payment.Reference).HasMaxLength(Payment.ReferenceMaxLength);
        builder.Property(payment => payment.GatewayId).HasMaxLength(Payment.GatewayIdMaxLength);
        builder.Property(payment => payment.Note)
               .HasMaxLength(PaymentNote.MaxLength)
               .HasConversion(note => note!.Value, value => PaymentNote.Create(value).Value);
        builder.Property(payment => payment.CreatedOnUtc);
        builder.Property(payment => payment.UpdatedOnUtc);
        builder.Property(payment => payment.LastAskedOnUtc);

        // Of two changes to one payment made at the same time, only one is saved.
        builder.Property<uint>("Version")
               .HasColumnName("xmin")
               .HasColumnType("xid")
               .IsRowVersion();

        // PostgreSQL treats nulls as different from each other, so cash payments, without a reference, don't collide.
        builder.HasIndex(payment => payment.Reference)
               .IsUnique();

        // Restrict: a record of money is never deleted with something else.
        builder.HasOne<Order>()
               .WithMany()
               .HasForeignKey(payment => payment.OrderId)
               .OnDelete(DeleteBehavior.Restrict);
    }
}
