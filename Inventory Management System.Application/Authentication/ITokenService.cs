namespace Inventory_Management_System.Application.Authentication;

public interface ITokenService
{
    Task<(string AccessToken, string RefreshToken)> IssueAsync(
        int userId,
        string username,
        IReadOnlyCollection<string> roles,
        string? familyId = null,
        CancellationToken cancellationToken = default);

    Task<(string AccessToken, string RefreshToken)> RefreshAsync(
        string refreshToken,
        CancellationToken cancellationToken = default);

    Task RevokeAsync(int userId, string? refreshToken = null, CancellationToken cancellationToken = default);
}
