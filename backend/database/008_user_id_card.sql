-- 实名/身份证信息（账号本人）

USE HomeworkTutor;

GO



IF COL_LENGTH('dbo.Users', 'RealName') IS NULL

    ALTER TABLE Users ADD RealName NVARCHAR(32) NULL;

GO



IF COL_LENGTH('dbo.Users', 'IdCardNumber') IS NULL

    ALTER TABLE Users ADD IdCardNumber NVARCHAR(18) NULL;

GO



IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_Users_IdCardNumber' AND object_id = OBJECT_ID(N'dbo.Users'))

    CREATE UNIQUE INDEX UX_Users_IdCardNumber ON Users(IdCardNumber) WHERE IdCardNumber IS NOT NULL;

GO

