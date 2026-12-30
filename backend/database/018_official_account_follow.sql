-- 公众号关注状态（小程序引导关注 / 事件回调写入）
IF COL_LENGTH(N'dbo.Users', N'OfficialAccountFollowed') IS NULL
BEGIN
    ALTER TABLE dbo.Users ADD OfficialAccountFollowed BIT NOT NULL
        CONSTRAINT DF_Users_OfficialAccountFollowed DEFAULT (0);
    PRINT N'Users.OfficialAccountFollowed added';
END
GO

IF COL_LENGTH(N'dbo.Users', N'OfficialAccountOpenId') IS NULL
BEGIN
    ALTER TABLE dbo.Users ADD OfficialAccountOpenId NVARCHAR(64) NULL;
    PRINT N'Users.OfficialAccountOpenId added';
END
GO

IF COL_LENGTH(N'dbo.Users', N'OfficialAccountFollowedAt') IS NULL
BEGIN
    ALTER TABLE dbo.Users ADD OfficialAccountFollowedAt DATETIME2 NULL;
    PRINT N'Users.OfficialAccountFollowedAt added';
END
GO

IF NOT EXISTS (
    SELECT 1 FROM sys.indexes
    WHERE name = N'IX_Users_OfficialAccountOpenId' AND object_id = OBJECT_ID(N'dbo.Users'))
BEGIN
    CREATE INDEX IX_Users_OfficialAccountOpenId
        ON dbo.Users(OfficialAccountOpenId)
        WHERE OfficialAccountOpenId IS NOT NULL;
END
GO

IF OBJECT_ID(N'dbo.OfficialAccountPendingFollows', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.OfficialAccountPendingFollows
    (
        OfficialAccountOpenId NVARCHAR(64)  NOT NULL CONSTRAINT PK_OfficialAccountPendingFollows PRIMARY KEY,
        UnionId               NVARCHAR(64)  NULL,
        Followed              BIT           NOT NULL CONSTRAINT DF_OaPending_Followed DEFAULT (1),
        UpdatedAt             DATETIME2     NOT NULL CONSTRAINT DF_OaPending_UpdatedAt DEFAULT (SYSUTCDATETIME())
    );
    CREATE INDEX IX_OaPending_UnionId ON dbo.OfficialAccountPendingFollows(UnionId) WHERE UnionId IS NOT NULL;
    PRINT N'OfficialAccountPendingFollows created';
END
GO
