using Inventory_Management_System.Application.Authentication;
using Inventory_Management_System.Infrastructure.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace Inventory_Management_System.API.Controllers;

[ApiController]
[Route("api/v1/auth")]
public sealed class AuthController(
    UserManager<ApplicationUser> userManager,
    ITokenService tokenService) : ControllerBase
{
    private const string RefreshCookieName = "ims_refresh_token";

    [AllowAnonymous]
    [HttpPost("register")]
    public async Task<IActionResult> Register(RegisterRequest request, CancellationToken cancellationToken)
    {
        var user = new ApplicationUser
        {
            UserName = request.Username.Trim(),
            Email = request.Email.Trim(),
            IsActive = true
        };

        var result = await userManager.CreateAsync(user, request.Password);
        if (!result.Succeeded)
        {
            return BadRequest(new
            {
                errors = result.Errors.Select(error => new { error.Code, error.Description })
            });
        }

        var roleResult = await userManager.AddToRoleAsync(user, "Staff");
        if (!roleResult.Succeeded)
        {
            await userManager.DeleteAsync(user);
            return Problem("The account could not be assigned its default role.");
        }

        return StatusCode(StatusCodes.Status201Created, new
        {
            user.Id,
            Username = user.UserName,
            user.Email,
            Role = "Staff",
            user.IsActive
        });
    }

    [AllowAnonymous]
    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginRequest request, CancellationToken cancellationToken)
    {
        var user = await userManager.FindByNameAsync(request.Username.Trim());
        if (user is null || !user.IsActive)
        {
            return Unauthorized(new { message = "Invalid credentials." });
        }

        if (await userManager.IsLockedOutAsync(user))
        {
            return Unauthorized(new { message = "The account is temporarily locked." });
        }

        if (!await userManager.CheckPasswordAsync(user, request.Password))
        {
            await userManager.AccessFailedAsync(user);
            return Unauthorized(new { message = "Invalid credentials." });
        }

        await userManager.ResetAccessFailedCountAsync(user);
        var roles = (await userManager.GetRolesAsync(user)).ToArray();
        var tokens = await tokenService.IssueAsync(user.Id, user.UserName!, roles, cancellationToken: cancellationToken);
        SetRefreshCookie(tokens.RefreshToken);

        return Ok(new { accessToken = tokens.AccessToken, expiresIn = 900 });
    }

    [AllowAnonymous]
    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh(CancellationToken cancellationToken)
    {
        if (!Request.Cookies.TryGetValue(RefreshCookieName, out var refreshToken))
        {
            return Unauthorized(new { message = "Refresh token is required." });
        }

        try
        {
            var tokens = await tokenService.RefreshAsync(refreshToken, cancellationToken);
            SetRefreshCookie(tokens.RefreshToken);
            return Ok(new { accessToken = tokens.AccessToken, expiresIn = 900 });
        }
        catch (UnauthorizedAccessException)
        {
            Response.Cookies.Delete(RefreshCookieName);
            return Unauthorized(new { message = "Refresh token is invalid." });
        }
    }

    [Authorize]
    [HttpPost("logout")]
    public IActionResult Logout()
    {
        Response.Cookies.Delete(RefreshCookieName, new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Lax,
            Path = "/api/v1/auth"
        });
        return NoContent();
    }

    private void SetRefreshCookie(string refreshToken)
    {
        Response.Cookies.Append(RefreshCookieName, refreshToken, new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Lax,
            Expires = DateTimeOffset.UtcNow.AddDays(7),
            Path = "/api/v1/auth"
        });
    }

    public sealed record RegisterRequest(string Username, string Email, string Password);
    public sealed record LoginRequest(string Username, string Password);
}
