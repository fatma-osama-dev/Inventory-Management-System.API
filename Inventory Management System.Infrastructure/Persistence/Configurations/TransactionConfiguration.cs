using Inventory_Management_System.Domain.Entities;
using Inventory_Management_System.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory_Management_System.Infrastructure.Persistence.Configurations;

public sealed class TransactionConfiguration : IEntityTypeConfiguration<Transaction>
{
    public void Configure(EntityTypeBuilder<Transaction> builder)
    {
        builder.ToTable("Transactions");
        builder.HasKey(transaction => transaction.Id);
        builder.Property(transaction => transaction.Type).HasConversion<int>().IsRequired();
        builder.Property(transaction => transaction.Date).IsRequired();
        builder.Property(transaction => transaction.TotalAmount).HasPrecision(18, 2).IsRequired();
        builder.Property(transaction => transaction.RowVersion).IsRowVersion();
        builder.Ignore(transaction => transaction.User);

        builder.HasOne(transaction => transaction.Product)
            .WithMany(product => product.Transactions)
            .HasForeignKey(transaction => transaction.ProductId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(transaction => transaction.UserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
