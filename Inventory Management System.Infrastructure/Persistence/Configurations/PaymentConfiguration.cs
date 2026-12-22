using Inventory_Management_System.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory_Management_System.Infrastructure.Persistence.Configurations;

public sealed class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder.ToTable("Payments", tableBuilder =>
            tableBuilder.HasCheckConstraint("CK_Payments_Amount_Positive", "[Amount] > 0"));
        builder.HasKey(payment => payment.Id);
        builder.Property(payment => payment.PaymentMethod).HasConversion<int>().IsRequired();
        builder.Property(payment => payment.Amount).HasPrecision(18, 2).IsRequired();
        builder.Property(payment => payment.PaymentStatus).HasConversion<int>().IsRequired();
        builder.HasIndex(payment => payment.TransactionId);
        builder.HasIndex(payment => payment.PaymentStatus);

        builder.HasOne(payment => payment.Transaction)
            .WithMany(transaction => transaction.Payments)
            .HasForeignKey(payment => payment.TransactionId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);
    }
}
