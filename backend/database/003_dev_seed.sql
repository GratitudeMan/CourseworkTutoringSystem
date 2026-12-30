-- 本地测试种子数据（MVP 开发用）
USE HomeworkTutor;
GO

IF NOT EXISTS (SELECT 1 FROM Users WHERE Id = 1)
BEGIN
    SET IDENTITY_INSERT Users ON;
    INSERT INTO Users (Id, OpenId, NickName, Role, CreatedAt, UpdatedAt)
    VALUES (1, N'dev_openid_001', N'测试家长', 1, SYSUTCDATETIME(), SYSUTCDATETIME());
    SET IDENTITY_INSERT Users OFF;
END
GO

IF NOT EXISTS (SELECT 1 FROM Students WHERE Id = 1)
BEGIN
    SET IDENTITY_INSERT Students ON;
    INSERT INTO Students (Id, UserId, NickName, Grade, CurrentGradeFocus, CreatedAt, UpdatedAt)
    VALUES (1, 1, N'小明', 5, 5, SYSUTCDATETIME(), SYSUTCDATETIME());
    SET IDENTITY_INSERT Students OFF;
END
GO

-- 可选：插入 1 道公共题，用于以后 SQL 查询验证（不涉及 Qdrant）
IF NOT EXISTS (SELECT 1 FROM PublicQuestions WHERE Id = 1)
BEGIN
    SET IDENTITY_INSERT PublicQuestions ON;
    INSERT INTO PublicQuestions (
        Id, PublicCode, Subject, Grade, QuestionType, Stem, StemHash,
        StandardAnswer, Difficulty, SourceType, PublishStatus, ContributionCount,
        CreatedAt, UpdatedAt, PublishedAt
    ) VALUES (
        1, N'PQ000001', N'数学', 5, 3,
        N'计算 2/5 + 1/3 = ?',
        'SEED0001',
        N'11/15', 3, 1, 1, 1,
        SYSUTCDATETIME(), SYSUTCDATETIME(), SYSUTCDATETIME()
    );
    SET IDENTITY_INSERT PublicQuestions OFF;
END
GO

PRINT N'测试种子数据就绪';
GO
