-- LLM / agent call usage logs for token metering and cost analysis.
IF OBJECT_ID(N'dbo.LlmUsageLogs', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.LlmUsageLogs
    (
        Id               BIGINT         NOT NULL IDENTITY(1, 1),
        UserId           BIGINT         NULL,
        StudentId        BIGINT         NULL,
        Feature          NVARCHAR(64)   NOT NULL,
        Provider         NVARCHAR(32)   NOT NULL,
        Model            NVARCHAR(128)  NULL,
        PromptTokens     INT            NULL,
        CompletionTokens INT            NULL,
        TotalTokens      INT            NULL,
        LatencyMs        INT            NULL,
        Success          BIT            NOT NULL CONSTRAINT DF_LlmUsageLogs_Success DEFAULT (0),
        ErrorMessage     NVARCHAR(500)  NULL,
        RefType          NVARCHAR(32)   NULL,
        RefId            BIGINT         NULL,
        ExternalId       NVARCHAR(128)  NULL,
        CreatedAt        DATETIME2(7)   NOT NULL,
        CONSTRAINT PK_LlmUsageLogs PRIMARY KEY (Id)
    );

    CREATE INDEX IX_LlmUsageLogs_CreatedAt ON dbo.LlmUsageLogs (CreatedAt DESC);
    CREATE INDEX IX_LlmUsageLogs_Feature_CreatedAt ON dbo.LlmUsageLogs (Feature, CreatedAt DESC);
    CREATE INDEX IX_LlmUsageLogs_UserId_CreatedAt ON dbo.LlmUsageLogs (UserId, CreatedAt DESC);
    CREATE INDEX IX_LlmUsageLogs_StudentId_CreatedAt ON dbo.LlmUsageLogs (StudentId, CreatedAt DESC);
    CREATE INDEX IX_LlmUsageLogs_Provider_CreatedAt ON dbo.LlmUsageLogs (Provider, CreatedAt DESC);
END
GO
