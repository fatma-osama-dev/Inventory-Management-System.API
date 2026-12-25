BEGIN TRANSACTION;


DELETE FROM dbo.AspNetUserRoles
WHERE UserId = 2 AND RoleId = 6;


IF NOT EXISTS (SELECT 1 FROM dbo.AspNetUserRoles WHERE UserId = 2 AND RoleId = 4)
    INSERT INTO dbo.AspNetUserRoles (UserId, RoleId) VALUES (2, 4);


DELETE FROM dbo.AspNetUserRoles
WHERE UserId = 1;

INSERT INTO dbo.AspNetUserRoles (UserId, RoleId) VALUES (1, 6);

COMMIT TRANSACTION;
