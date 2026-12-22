using Inventory_Management_System.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory_Management_System.Infrastructure.Persistence.Configurations;

public sealed class LowStockAlertConfiguration : IEntityTypeConfiguration<LowStockAlert>
{
    public void Configure(EntityTypeBuilder<LowStockAlert> builder)
    {
        builder.ToTable("LowStockAlerts");
        builder.HasKey(alert => alert.Id);
        builder.Property(alert => alert.Threshold).IsRequired();
        builder.Property(alert => alert.AlertSent).IsRequired();
        builder.Property(alert => alert.Date).IsRequired();

        builder.HasOne(alert => alert.Product)
            .WithMany(product => product.LowStockAlerts)
            .HasForeignKey(alert => alert.ProductId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);
    }
}
