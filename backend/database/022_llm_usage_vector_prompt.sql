-- LLM 用量日志：向量简化提示词标记与原文
IF COL_LENGTH(N'dbo.LlmUsageLogs', N'VectorSimplified') IS NULL
BEGIN
    ALTER TABLE dbo.LlmUsageLogs ADD VectorSimplified BIT NOT NULL
        CONSTRAINT DF_LlmUsageLogs_VectorSimplified DEFAULT (0);
END
GO

IF COL_LENGTH(N'dbo.LlmUsageLogs', N'PromptText') IS NULL
BEGIN
    ALTER TABLE dbo.LlmUsageLogs ADD PromptText NVARCHAR(MAX) NULL;
END
GO
