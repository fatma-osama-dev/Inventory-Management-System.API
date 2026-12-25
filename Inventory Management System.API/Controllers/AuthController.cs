using Inventory_Management_System.Application.Authentication;
using Inventory_Management_System.Infrastructure.Identity;
using Inventory_Management_System.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using System.Text;

namespace Inventory_Management_System.API.Controllers;

[ApiController]
[Route("api/v1/auth")]
public sealed class AuthController(
    UserManager<ApplicationUser> userManager,
    ITokenService tokenService,
    IEmailSender emailSender,
    ApplicationDbContext db) : ControllerBase
{
    private const string RefreshCookieName = "ims_refresh_token";

    [AllowAnonymous]
    [HttpPost("register")]
    public async Task<IActionResult> Register(RegisterRequest request, CancellationToken cancellationToken)
    {
        if (!HasFourUniqueCharacters(request.Password)) return BadRequest(new { message = "Password must contain at least four unique characters." });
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
    [EnableRateLimiting("auth")]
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
    [EnableRateLimiting("auth")]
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
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        if (User.Identity?.IsAuthenticated == true && int.TryParse(User.FindFirst("sub")?.Value, out var userId))
        {
            Request.Cookies.TryGetValue(RefreshCookieName, out var refreshToken);
            await tokenService.RevokeAsync(userId, refreshToken, cancellationToken);
        }
        Response.Cookies.Delete(RefreshCookieName, new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Lax,
            Path = "/api/v1/auth"
        });
        return NoContent();
    }

    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [HttpPost("forgot-password")]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordRequest request, CancellationToken cancellationToken)
    {
        var user = await userManager.FindByEmailAsync(request.Email.Trim());
        if (user is not null)
        {
            var recent = await db.PasswordResetOtps.AnyAsync(otp => otp.UserId == user.Id && otp.CreatedAtUtc >= DateTime.UtcNow.AddSeconds(-60) && otp.ConsumedAtUtc == null, cancellationToken);
            if (!recent)
            {
                var otp = RandomNumberGenerator.GetInt32(100000, 1000000).ToString();
                db.PasswordResetOtps.Add(new PasswordResetOtp
                {
                    UserId = user.Id,
                    OtpHash = Hash(otp),
                    CreatedAtUtc = DateTime.UtcNow,
                    ExpiresAtUtc = DateTime.UtcNow.AddMinutes(10)
                });
                await db.SaveChangesAsync(cancellationToken);
                await emailSender.SendAsync(user.Email!, "IMS password reset code", $"Your password reset code is {otp}.", cancellationToken);
            }
        }
        return Accepted();
    }

    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [HttpPost("verify-reset-otp")]
    public async Task<IActionResult> VerifyResetOtp(VerifyResetOtpRequest request, CancellationToken cancellationToken)
    {
        var user = await userManager.FindByEmailAsync(request.Email.Trim());
        var record = user is null
            ? null
            : await db.PasswordResetOtps
                .Where(otp => otp.UserId == user.Id && otp.ConsumedAtUtc == null)
                .OrderByDescending(otp => otp.CreatedAtUtc)
                .FirstOrDefaultAsync(cancellationToken);
        var now = DateTime.UtcNow;
        if (record is null || record.ExpiresAtUtc <= now || record.FailedAttempts >= 5)
        {
            return BadRequest(new { message = "The reset request is invalid." });
        }

        if (!CryptographicOperations.FixedTimeEquals(Convert.FromHexString(record.OtpHash), Convert.FromHexString(Hash(request.Otp))))
        {
            record.FailedAttempts++;
            await db.SaveChangesAsync(cancellationToken);
            return BadRequest(new { message = "The reset request is invalid." });
        }

        var resetToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        record.ResetTokenHash = Hash(resetToken);
        record.ResetTokenExpiresAtUtc = now.AddMinutes(10);
        await db.SaveChangesAsync(cancellationToken);

        return Ok(new { resetToken, expiresInSeconds = 600 });
    }

    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [HttpPost("reset-password")]
    public async Task<IActionResult> ResetPassword(ResetPasswordRequest request, CancellationToken cancellationToken)
    {
        if (!HasFourUniqueCharacters(request.NewPassword)) return BadRequest(new { message = "Password must contain at least four unique characters." });
        var user = await userManager.FindByEmailAsync(request.Email.Trim());
        if (user is null) return BadRequest(new { message = "The reset request is invalid." });
        var record = await db.PasswordResetOtps.Where(otp => otp.UserId == user.Id && otp.ConsumedAtUtc == null).OrderByDescending(otp => otp.CreatedAtUtc).FirstOrDefaultAsync(cancellationToken);
        var now = DateTime.UtcNow;
        if (record is null || record.ExpiresAtUtc <= now || record.FailedAttempts >= 5 || record.ResetTokenExpiresAtUtc is null || record.ResetTokenExpiresAtUtc <= now || string.IsNullOrEmpty(record.ResetTokenHash)) return BadRequest(new { message = "The reset request is invalid." });
        if (!CryptographicOperations.FixedTimeEquals(Convert.FromHexString(record.ResetTokenHash), Convert.FromHexString(Hash(request.ResetToken)))) return BadRequest(new { message = "The reset request is invalid." });
        var resetToken = await userManager.GeneratePasswordResetTokenAsync(user);
        var result = await userManager.ResetPasswordAsync(user, resetToken, request.NewPassword);
        if (!result.Succeeded) return BadRequest(result.Errors);
        record.ConsumedAtUtc = DateTime.UtcNow;
        record.ResetTokenHash = null;
        record.ResetTokenExpiresAtUtc = null;
        await db.SaveChangesAsync(cancellationToken);
        await tokenService.RevokeAsync(user.Id, cancellationToken: cancellationToken);
        return NoContent();
    }

    [Authorize]
    [HttpPost("change-password")]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest request, CancellationToken cancellationToken)
    {
        if (!HasFourUniqueCharacters(request.NewPassword)) return BadRequest(new { message = "Password must contain at least four unique characters." });
        var user = await userManager.GetUserAsync(User);
        if (user is null) return Unauthorized();
        var result = await userManager.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
        if (!result.Succeeded) return BadRequest(result.Errors);
        await tokenService.RevokeAsync(user.Id, cancellationToken: cancellationToken);
        return NoContent();
    }

    [AllowAnonymous]
    [HttpGet("google")]
    public IActionResult Google() => Problem("Google OAuth credentials and callback configuration are not configured.", statusCode: StatusCodes.Status503ServiceUnavailable);

    [AllowAnonymous]
    [HttpGet("google/callback")]
    public IActionResult GoogleCallback() => Problem("Google OAuth credentials and callback configuration are not configured.", statusCode: StatusCodes.Status503ServiceUnavailable);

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
    public sealed record ForgotPasswordRequest(string Email);
    public sealed record VerifyResetOtpRequest(string Email, string Otp);
    public sealed record ResetPasswordRequest(string Email, string ResetToken, string NewPassword);
    public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    private static bool HasFourUniqueCharacters(string value) => value.Distinct().Count() >= 4;
}
