-- 训练变式：指纹缓存列 + 预生成任务表
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

IF COL_LENGTH(N'dbo.QuestionBank', N'VariantKey') IS NULL
BEGIN
    ALTER TABLE dbo.QuestionBank ADD VariantKey NVARCHAR(64) NULL;
    PRINT N'QuestionBank.VariantKey added';
END
GO

SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_QuestionBank_VariantKey' AND object_id = OBJECT_ID(N'dbo.QuestionBank'))
BEGIN
    CREATE INDEX IX_QuestionBank_VariantKey ON dbo.QuestionBank(VariantKey) WHERE VariantKey IS NOT NULL;
END
GO

IF OBJECT_ID(N'dbo.TrainingVariantPrepJobs', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.TrainingVariantPrepJobs
    (
        Id            BIGINT         NOT NULL IDENTITY(1,1) CONSTRAINT PK_TrainingVariantPrepJobs PRIMARY KEY,
        HomeworkId    BIGINT         NOT NULL,
        StudentId     BIGINT         NOT NULL,
        Status        TINYINT        NOT NULL CONSTRAINT DF_TVPJ_Status DEFAULT (0), -- 0queued 1running 2done 3failed
        Progress      TINYINT        NOT NULL CONSTRAINT DF_TVPJ_Progress DEFAULT (0),
        Stage         NVARCHAR(40)   NULL,
        NeededCount   INT            NOT NULL CONSTRAINT DF_TVPJ_Needed DEFAULT (0),
        ReadyCount    INT            NOT NULL CONSTRAINT DF_TVPJ_Ready DEFAULT (0),
        ErrorMessage  NVARCHAR(500)  NULL,
        CreatedAt     DATETIME2      NOT NULL,
        UpdatedAt     DATETIME2      NOT NULL,
        CompletedAt   DATETIME2      NULL,
        CONSTRAINT FK_TVPJ_Homework FOREIGN KEY (HomeworkId) REFERENCES dbo.Homeworks(Id)
    );
    CREATE INDEX IX_TVPJ_Homework ON dbo.TrainingVariantPrepJobs(HomeworkId, Status);
    PRINT N'TrainingVariantPrepJobs created';
END
GO
