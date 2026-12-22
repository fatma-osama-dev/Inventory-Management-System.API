using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Inventory_Management_System.Application.Authentication;
using Inventory_Management_System.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Inventory_Management_System.Infrastructure.Identity;

public sealed class TokenService(
    UserManager<ApplicationUser> userManager,
    ApplicationDbContext dbContext,
    IOptions<JwtOptions> options) : ITokenService
{
    private readonly JwtOptions _options = options.Value;

    public async Task<(string AccessToken, string RefreshToken)> IssueAsync(
        int userId,
        string username,
        IReadOnlyCollection<string> roles,
        string? familyId = null,
        CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var rawRefreshToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
        var tokenHash = Hash(rawRefreshToken);
        var sessionFamily = familyId ?? Guid.NewGuid().ToString("N");

        dbContext.RefreshTokens.Add(new RefreshToken
        {
            UserId = userId,
            TokenHash = tokenHash,
            FamilyId = sessionFamily,
            CreatedAtUtc = now,
            ExpiresAtUtc = now.AddDays(_options.RefreshTokenDays),
            SessionExpiresAtUtc = now.AddDays(_options.SessionLifetimeDays)
        });
        await dbContext.SaveChangesAsync(cancellationToken);

        return (CreateAccessToken(userId, username, roles, now), rawRefreshToken);
    }

    public async Task<(string AccessToken, string RefreshToken)> RefreshAsync(
        string refreshToken,
        CancellationToken cancellationToken = default)
    {
        var hash = Hash(refreshToken);
        var stored = await dbContext.RefreshTokens
            .Include(token => token.User)
            .SingleOrDefaultAsync(token => token.TokenHash == hash, cancellationToken)
            ?? throw new UnauthorizedAccessException("The refresh token is invalid.");

        if (stored.RevokedAtUtc.HasValue)
        {
            await RevokeFamilyAsync(stored.FamilyId, cancellationToken);
            throw new UnauthorizedAccessException("Refresh token reuse was detected.");
        }

        var now = DateTime.UtcNow;
        if (stored.ExpiresAtUtc <= now || stored.SessionExpiresAtUtc <= now || !stored.User.IsActive)
        {
            throw new UnauthorizedAccessException("The refresh token is expired or inactive.");
        }

        var roles = (await userManager.GetRolesAsync(stored.User)).ToArray();
        stored.RevokedAtUtc = now;
        var issued = await IssueAsync(stored.User.Id, stored.User.UserName!, roles, stored.FamilyId, cancellationToken);
        stored.ReplacedByTokenHash = Hash(issued.RefreshToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        return issued;
    }

    public async Task RevokeAsync(int userId, string? refreshToken = null, CancellationToken cancellationToken = default)
    {
        var query = dbContext.RefreshTokens.Where(token => token.UserId == userId && token.RevokedAtUtc == null);
        if (!string.IsNullOrWhiteSpace(refreshToken))
        {
            var hash = Hash(refreshToken);
            query = query.Where(token => token.TokenHash == hash);
        }

        await query.ExecuteUpdateAsync(
            setters => setters.SetProperty(token => token.RevokedAtUtc, DateTime.UtcNow),
            cancellationToken);
    }

    private string CreateAccessToken(int userId, string username, IReadOnlyCollection<string> roles, DateTime now)
    {
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, userId.ToString()),
            new(JwtRegisteredClaimNames.UniqueName, username),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N"))
        };
        claims.AddRange(roles.Select(role => new Claim(ClaimTypes.Role, role)));

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_options.SigningKey));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(
            issuer: _options.Issuer,
            audience: _options.Audience,
            claims: claims,
            notBefore: now,
            expires: now.AddMinutes(_options.AccessTokenMinutes),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private async Task RevokeFamilyAsync(string familyId, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        await dbContext.RefreshTokens
            .Where(token => token.FamilyId == familyId && token.RevokedAtUtc == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(token => token.RevokedAtUtc, now), cancellationToken);
    }

    private static string Hash(string value)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    }
}
