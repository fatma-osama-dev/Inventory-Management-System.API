SELECT TOP 5 Id, UserId, CreatedAtUtc, ExpiresAtUtc, ConsumedAtUtc, FailedAttempts
FROM dbo.PasswordResetOtps
ORDER BY Id DESC;
