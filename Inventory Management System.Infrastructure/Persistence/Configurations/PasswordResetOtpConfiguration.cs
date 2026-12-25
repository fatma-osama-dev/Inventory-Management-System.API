using Inventory_Management_System.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory_Management_System.Infrastructure.Persistence.Configurations;

public sealed class PasswordResetOtpConfiguration : IEntityTypeConfiguration<PasswordResetOtp>
{
    public void Configure(EntityTypeBuilder<PasswordResetOtp> builder)
    {
        builder.ToTable("PasswordResetOtps");
        builder.HasKey(otp => otp.Id);
        builder.Property(otp => otp.OtpHash).HasMaxLength(128).IsRequired();
        builder.Property(otp => otp.ResetTokenHash).HasMaxLength(128);
        builder.HasIndex(otp => new { otp.UserId, otp.CreatedAtUtc });
        builder.HasOne(otp => otp.User)
            .WithMany()
            .HasForeignKey(otp => otp.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
