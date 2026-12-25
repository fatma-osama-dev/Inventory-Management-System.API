namespace Inventory_Management_System.Infrastructure.Identity;

public sealed class PasswordResetOtp
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public string OtpHash { get; set; } = string.Empty;
    public DateTime ExpiresAtUtc { get; set; }
    public DateTime? ConsumedAtUtc { get; set; }
    public int FailedAttempts { get; set; }
    public string? ResetTokenHash { get; set; }
    public DateTime? ResetTokenExpiresAtUtc { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public ApplicationUser User { get; set; } = null!;
}
