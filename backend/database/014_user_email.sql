-- Users.Email for email verification login
SET QUOTED_IDENTIFIER ON;
GO

IF COL_LENGTH('dbo.Users', 'Email') IS NULL
BEGIN
    ALTER TABLE dbo.Users ADD Email NVARCHAR(128) NULL;
END
GO

IF NOT EXISTS (
    SELECT 1 FROM sys.indexes WHERE name = N'IX_Users_Email' AND object_id = OBJECT_ID(N'dbo.Users')
)
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX IX_Users_Email
        ON dbo.Users (Email)
        WHERE Email IS NOT NULL;
END
GO
