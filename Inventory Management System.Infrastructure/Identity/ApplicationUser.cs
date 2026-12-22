using Microsoft.AspNetCore.Identity;

namespace Inventory_Management_System.Infrastructure.Identity;

public sealed class ApplicationUser : IdentityUser<int>
{
    public bool IsActive { get; set; } = true;
}
