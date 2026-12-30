-- 账号密码 / 手机号登录字段
USE HomeworkTutor;
GO

IF COL_LENGTH('dbo.Users', 'UserName') IS NULL
    ALTER TABLE Users ADD UserName NVARCHAR(64) NULL;
GO

IF COL_LENGTH('dbo.Users', 'Phone') IS NULL
    ALTER TABLE Users ADD Phone NVARCHAR(20) NULL;
GO

IF COL_LENGTH('dbo.Users', 'PasswordHash') IS NULL
    ALTER TABLE Users ADD PasswordHash NVARCHAR(256) NULL;
GO

-- UserName 不做唯一索引（见 009_drop_username_unique.sql）

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_Users_Phone' AND object_id = OBJECT_ID(N'dbo.Users'))
    CREATE UNIQUE INDEX UX_Users_Phone ON Users(Phone) WHERE Phone IS NOT NULL;
GO

-- 开发账号：demo / Demo123!  （哈希在应用启动时如为空再补，或此处占位由后端首次登录校正）
UPDATE Users
SET UserName = N'demo',
    Phone = N'13800000001',
    NickName = ISNULL(NickName, N'测试家长'),
    UpdatedAt = SYSUTCDATETIME()
WHERE Id = 1 AND (UserName IS NULL OR UserName = N'');
GO
