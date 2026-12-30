-- 021: 历史 UTC 时间戳纠正为北京时间（+8 小时）
-- 新代码已用 AppClock.ChinaNow；本脚本把旧数据 +8。
-- 各库执行一次即可（有 __MigrationFlags 防重复）。

SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

IF OBJECT_ID(N'dbo.__MigrationFlags', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.__MigrationFlags
    (
        FlagName NVARCHAR(64) NOT NULL PRIMARY KEY,
        AppliedAt DATETIME2(7) NOT NULL
    );
END
GO

IF EXISTS (SELECT 1 FROM dbo.__MigrationFlags WHERE FlagName = N'021_utc_to_china_plus8')
BEGIN
    PRINT N'021 already applied, skip.';
END
ELSE
BEGIN
    BEGIN TRAN;

    UPDATE dbo.Users SET CreatedAt = DATEADD(HOUR, 8, CreatedAt), UpdatedAt = DATEADD(HOUR, 8, UpdatedAt);
    UPDATE dbo.Students SET CreatedAt = DATEADD(HOUR, 8, CreatedAt), UpdatedAt = DATEADD(HOUR, 8, UpdatedAt);
    UPDATE dbo.Homeworks SET
        SubmittedAt = DATEADD(HOUR, 8, SubmittedAt),
        CreatedAt = DATEADD(HOUR, 8, CreatedAt),
        CompletedAt = CASE WHEN CompletedAt IS NULL THEN NULL ELSE DATEADD(HOUR, 8, CompletedAt) END;
    UPDATE dbo.AnalysisTasks SET
        CreatedAt = DATEADD(HOUR, 8, CreatedAt),
        StartedAt = CASE WHEN StartedAt IS NULL THEN NULL ELSE DATEADD(HOUR, 8, StartedAt) END,
        CompletedAt = CASE WHEN CompletedAt IS NULL THEN NULL ELSE DATEADD(HOUR, 8, CompletedAt) END;
    UPDATE dbo.WrongQuestions SET CreatedAt = DATEADD(HOUR, 8, CreatedAt);
    UPDATE dbo.ChatSessions SET CreatedAt = DATEADD(HOUR, 8, CreatedAt), UpdatedAt = DATEADD(HOUR, 8, UpdatedAt);
    UPDATE dbo.ChatMessages SET CreatedAt = DATEADD(HOUR, 8, CreatedAt);
    UPDATE dbo.TrainingPlans SET
        CreatedAt = DATEADD(HOUR, 8, CreatedAt),
        CompletedAt = CASE WHEN CompletedAt IS NULL THEN NULL ELSE DATEADD(HOUR, 8, CompletedAt) END;
    IF OBJECT_ID(N'dbo.StudentDailyAnalysisUsages', N'U') IS NOT NULL
        UPDATE dbo.StudentDailyAnalysisUsages SET UpdatedAt = DATEADD(HOUR, 8, UpdatedAt);

    IF OBJECT_ID(N'dbo.UserLlmSettings', N'U') IS NOT NULL
        UPDATE dbo.UserLlmSettings SET CreatedAt = DATEADD(HOUR, 8, CreatedAt), UpdatedAt = DATEADD(HOUR, 8, UpdatedAt);
    IF OBJECT_ID(N'dbo.QuestionEmbeddings', N'U') IS NOT NULL
        UPDATE dbo.QuestionEmbeddings SET CreatedAt = DATEADD(HOUR, 8, CreatedAt), UpdatedAt = DATEADD(HOUR, 8, UpdatedAt);
    IF OBJECT_ID(N'dbo.TrainingVariantPrepJobs', N'U') IS NOT NULL
        UPDATE dbo.TrainingVariantPrepJobs SET
            CreatedAt = DATEADD(HOUR, 8, CreatedAt),
            UpdatedAt = DATEADD(HOUR, 8, UpdatedAt),
            CompletedAt = CASE WHEN CompletedAt IS NULL THEN NULL ELSE DATEADD(HOUR, 8, CompletedAt) END;
    IF OBJECT_ID(N'dbo.LlmUsageLogs', N'U') IS NOT NULL
        UPDATE dbo.LlmUsageLogs SET CreatedAt = DATEADD(HOUR, 8, CreatedAt);

    INSERT INTO dbo.__MigrationFlags(FlagName, AppliedAt) VALUES (N'021_utc_to_china_plus8', SYSUTCDATETIME());
    COMMIT;
    PRINT N'021 applied: UTC timestamps shifted +8 to China local.';
END
GO
