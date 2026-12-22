using Inventory_Management_System.Infrastructure.Identity;
using Inventory_Management_System.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Inventory_Management_System.API.Controllers;

[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/v1/users")]
public sealed class UsersController(ApplicationDbContext db, UserManager<ApplicationUser> users, ILogger<UsersController> logger) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetAll(CancellationToken cancellationToken) =>
        Ok(await users.Users.AsNoTracking().Select(user => new { user.Id, Username = user.UserName, user.Email, user.IsActive }).ToListAsync(cancellationToken));

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Get(int id, CancellationToken cancellationToken)
    {
        var user = await users.Users.AsNoTracking().Where(item => item.Id == id).Select(item => new { item.Id, Username = item.UserName, item.Email, item.IsActive }).SingleOrDefaultAsync(cancellationToken);
        return user is null ? NotFound() : Ok(user);
    }

    [HttpPut("{id:int}/role")]
    public async Task<IActionResult> ChangeRole(int id, RoleRequest request, CancellationToken cancellationToken)
    {
        if (id == User.GetUserId()) return BadRequest(new { message = "Users cannot change their own role." });
        if (!AllowedRoles.Contains(request.Role)) return BadRequest(new { message = "Unsupported role." });
        var user = await users.FindByIdAsync(id.ToString());
        if (user is null) return NotFound();
        var current = await users.GetRolesAsync(user);
        if (current.Contains("Admin") && request.Role != "Admin" && await IsLastActiveAdmin(user.Id, cancellationToken)) return Conflict(new { message = "The last active Admin cannot be demoted." });
        var result = await users.RemoveFromRolesAsync(user, current);
        if (result.Succeeded) result = await users.AddToRoleAsync(user, request.Role);
        if (!result.Succeeded) return BadRequest(result.Errors);
        logger.LogInformation("User role changed. AdminUserId: {AdminUserId}, TargetUserId: {TargetUserId}, Role: {Role}", User.GetUserId(), id, request.Role);
        return NoContent();
    }

    [HttpPatch("{id:int}/status")]
    public async Task<IActionResult> ChangeStatus(int id, StatusRequest request, CancellationToken cancellationToken)
    {
        if (id == User.GetUserId()) return BadRequest(new { message = "Users cannot change their own status." });
        var user = await users.FindByIdAsync(id.ToString());
        if (user is null) return NotFound();
        var roles = await users.GetRolesAsync(user);
        if (roles.Contains("Admin") && !request.IsActive && await IsLastActiveAdmin(user.Id, cancellationToken)) return Conflict(new { message = "The last active Admin cannot be deactivated." });
        user.IsActive = request.IsActive;
        var result = await users.UpdateAsync(user);
        if (!result.Succeeded) return BadRequest(result.Errors);
        if (!request.IsActive) await db.RefreshTokens.Where(token => token.UserId == id && token.RevokedAtUtc == null).ExecuteUpdateAsync(setters => setters.SetProperty(token => token.RevokedAtUtc, DateTime.UtcNow), cancellationToken);
        logger.LogInformation("User status changed. AdminUserId: {AdminUserId}, TargetUserId: {TargetUserId}, IsActive: {IsActive}", User.GetUserId(), id, request.IsActive);
        return NoContent();
    }

    private async Task<bool> IsLastActiveAdmin(int excludingUserId, CancellationToken cancellationToken) =>
        await (from user in users.Users
               where user.Id != excludingUserId && user.IsActive
               join userRole in db.UserRoles on user.Id equals userRole.UserId
               join role in db.Roles on userRole.RoleId equals role.Id
               where role.Name == "Admin"
               select user.Id).AnyAsync(cancellationToken);

    private static readonly string[] AllowedRoles = ["Admin", "Manager", "Staff"];
    public sealed record RoleRequest(string Role);
    public sealed record StatusRequest(bool IsActive);
}

internal static class ClaimsPrincipalExtensions
{
    public static int GetUserId(this System.Security.Claims.ClaimsPrincipal principal) => int.Parse(principal.FindFirst("sub")?.Value ?? "0");
}
