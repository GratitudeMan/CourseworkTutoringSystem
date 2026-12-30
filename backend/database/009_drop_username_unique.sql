-- UserName 不需要唯一约束

USE HomeworkTutor;

GO



IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_Users_UserName' AND object_id = OBJECT_ID(N'dbo.Users'))

    DROP INDEX UX_Users_UserName ON dbo.Users;

GO

