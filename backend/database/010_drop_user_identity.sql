-- 撤销实名/身份证字段（产品不再收集）
IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_Users_IdCardNumber' AND object_id = OBJECT_ID(N'dbo.Users'))
    DROP INDEX UX_Users_IdCardNumber ON Users;
GO

IF COL_LENGTH('dbo.Users', 'IdCardNumber') IS NOT NULL
    ALTER TABLE Users DROP COLUMN IdCardNumber;
GO

IF COL_LENGTH('dbo.Users', 'RealName') IS NOT NULL
    ALTER TABLE Users DROP COLUMN RealName;
GO
