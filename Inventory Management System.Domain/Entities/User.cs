using Inventory_Management_System.Domain.Enums;

namespace Inventory_Management_System.Domain.Entities;

public class User
{
    public int Id { get; set; }
    public string Username { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public UserRole Role { get; set; }

    public ICollection<Transaction> Transactions { get; set; } = new List<Transaction>();
}
