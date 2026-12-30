-- Per-user LLM API settings for 「问 AI」(OpenAI-compatible providers).
IF OBJECT_ID(N'dbo.UserLlmSettings', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.UserLlmSettings
    (
        Id            BIGINT         NOT NULL IDENTITY(1, 1),
        UserId        BIGINT         NOT NULL,
        Provider      NVARCHAR(32)   NOT NULL,
        BaseUrl       NVARCHAR(256)  NULL,
        Model         NVARCHAR(128)  NOT NULL,
        ApiKeyCipher  NVARCHAR(MAX)  NOT NULL,
        Enabled       BIT            NOT NULL CONSTRAINT DF_UserLlmSettings_Enabled DEFAULT (1),
        CreatedAt     DATETIME2(7)   NOT NULL,
        UpdatedAt     DATETIME2(7)   NOT NULL,
        CONSTRAINT PK_UserLlmSettings PRIMARY KEY (Id),
        CONSTRAINT UQ_UserLlmSettings_UserId UNIQUE (UserId)
    );

    CREATE INDEX IX_UserLlmSettings_UserId ON dbo.UserLlmSettings (UserId);
END
GO
