/*
  课业辅导系统 - 公共题库 + RAG 向量索引元数据
  业务库: localhost\MSSQLSERVER01 (SQL Server 2022)
  向量库: Qdrant (docker-compose.yml)
  前置: 已执行 001_init_schema.sql
*/

USE HomeworkTutor;
GO

-- ============================================================
-- 用户贡献开关
-- ============================================================
IF NOT EXISTS (
    SELECT 1 FROM sys.columns
    WHERE object_id = OBJECT_ID(N'dbo.Users') AND name = N'AllowPublicContribute'
)
BEGIN
    ALTER TABLE Users ADD AllowPublicContribute BIT NOT NULL DEFAULT 0;
END
GO

-- ============================================================
-- 公共题库
-- ============================================================
IF OBJECT_ID(N'dbo.PublicQuestions', N'U') IS NULL
BEGIN
    CREATE TABLE PublicQuestions (
        Id                  BIGINT IDENTITY(1,1) PRIMARY KEY,
        PublicCode          NVARCHAR(32)  NOT NULL,
        Subject             NVARCHAR(16)  NOT NULL DEFAULT N'数学',
        Grade               TINYINT       NOT NULL,
        QuestionType        TINYINT       NOT NULL,
        Stem                NVARCHAR(MAX) NOT NULL,
        StemHash            CHAR(64)      NOT NULL,
        OptionsJson         NVARCHAR(MAX) NULL,
        StandardAnswer      NVARCHAR(MAX) NULL,
        AnswerKeyPoints     NVARCHAR(MAX) NULL,
        Difficulty          TINYINT       NOT NULL DEFAULT 3,
        SourceType          TINYINT       NOT NULL DEFAULT 1,  -- 1用户贡献 2人工 3AI变式
        PublishStatus       TINYINT       NOT NULL DEFAULT 0,  -- 0待审 1已发布 2下架
        QualityScore        DECIMAL(5,2)  NULL,
        OcrConfidence       DECIMAL(5,4)  NULL,
        ContributionCount   INT           NOT NULL DEFAULT 1,
        UsageCount          INT           NOT NULL DEFAULT 0,
        WrongRate           DECIMAL(5,4)  NULL,
        CropImageKey        NVARCHAR(512) NULL,
        IndexedAt           DATETIME2     NULL,
        QdrantPointIds      NVARCHAR(512) NULL,
        CreatedAt           DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME(),
        UpdatedAt           DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME(),
        PublishedAt         DATETIME2     NULL,
        CONSTRAINT UQ_PublicQuestions_StemHash UNIQUE (StemHash),
        CONSTRAINT UQ_PublicQuestions_PublicCode UNIQUE (PublicCode)
    );

    CREATE INDEX IX_PublicQuestions_Grade_Status
        ON PublicQuestions(Grade, PublishStatus, QuestionType);
END
GO

-- ============================================================
-- Questions 表扩展：关联公共题
-- ============================================================
IF NOT EXISTS (
    SELECT 1 FROM sys.columns
    WHERE object_id = OBJECT_ID(N'dbo.Questions') AND name = N'PublicQuestionId'
)
BEGIN
    ALTER TABLE Questions ADD
        PublicQuestionId  BIGINT NULL,
        ContributeStatus  TINYINT NOT NULL DEFAULT 0;  -- 0未处理 1已入库 2合并 3拒绝
END
GO

IF NOT EXISTS (
    SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_Questions_PublicQuestions'
)
BEGIN
    ALTER TABLE Questions ADD CONSTRAINT FK_Questions_PublicQuestions
        FOREIGN KEY (PublicQuestionId) REFERENCES PublicQuestions(Id);
END
GO

-- ============================================================
-- 贡献记录
-- ============================================================
IF OBJECT_ID(N'dbo.QuestionContributions', N'U') IS NULL
BEGIN
    CREATE TABLE QuestionContributions (
        Id                  BIGINT IDENTITY(1,1) PRIMARY KEY,
        PublicQuestionId    BIGINT        NULL,
        InstanceQuestionId  BIGINT        NOT NULL,
        StudentId           BIGINT        NOT NULL,
        HomeworkId          BIGINT        NOT NULL,
        ContributeStatus    TINYINT       NOT NULL DEFAULT 0,
        IsFirstContributor  BIT           NOT NULL DEFAULT 0,
        CreatedAt           DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME(),
        CONSTRAINT FK_QC_InstanceQuestion FOREIGN KEY (InstanceQuestionId) REFERENCES Questions(Id),
        CONSTRAINT FK_QC_PublicQuestion FOREIGN KEY (PublicQuestionId) REFERENCES PublicQuestions(Id),
        CONSTRAINT FK_QC_Student FOREIGN KEY (StudentId) REFERENCES Students(Id),
        CONSTRAINT FK_QC_Homework FOREIGN KEY (HomeworkId) REFERENCES Homeworks(Id)
    );

    CREATE INDEX IX_QuestionContributions_PublicQuestion
        ON QuestionContributions(PublicQuestionId, CreatedAt DESC);
END
GO

-- ============================================================
-- 公共题错因聚合（供 RAG diagnosis 文档 + 分析后台）
-- ============================================================
IF OBJECT_ID(N'dbo.PublicQuestionErrorStats', N'U') IS NULL
BEGIN
    CREATE TABLE PublicQuestionErrorStats (
        PublicQuestionId    BIGINT        NOT NULL,
        ErrorType           TINYINT       NOT NULL,
        OccurrenceCount     INT           NOT NULL DEFAULT 0,
        UpdatedAt           DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME(),
        PRIMARY KEY (PublicQuestionId, ErrorType),
        CONSTRAINT FK_PQES_PublicQuestion FOREIGN KEY (PublicQuestionId) REFERENCES PublicQuestions(Id)
    );
END
GO

-- ============================================================
-- 向量索引任务日志
-- ============================================================
IF OBJECT_ID(N'dbo.VectorIndexJobs', N'U') IS NULL
BEGIN
    CREATE TABLE VectorIndexJobs (
        Id              BIGINT IDENTITY(1,1) PRIMARY KEY,
        JobType         NVARCHAR(32)  NOT NULL DEFAULT N'daily_sync',
        StartedAt       DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME(),
        CompletedAt     DATETIME2     NULL,
        TotalCount      INT           NOT NULL DEFAULT 0,
        SuccessCount    INT           NOT NULL DEFAULT 0,
        FailCount       INT           NOT NULL DEFAULT 0,
        SkippedCount    INT           NOT NULL DEFAULT 0,
        ErrorMessage    NVARCHAR(MAX) NULL
    );
END
GO

-- ============================================================
-- 向量文档元数据（Qdrant 存 embedding，SQL 存文本与同步状态）
-- ============================================================
IF OBJECT_ID(N'dbo.VectorDocuments', N'U') IS NULL
BEGIN
    CREATE TABLE VectorDocuments (
        Id                  BIGINT IDENTITY(1,1) PRIMARY KEY,
        PublicQuestionId    BIGINT        NOT NULL,
        DocType             TINYINT       NOT NULL,  -- 1question 2solution 3diagnosis
        ContentText         NVARCHAR(MAX) NOT NULL,
        ContentHash         CHAR(64)      NOT NULL,
        QdrantPointId       BIGINT        NOT NULL,
        QdrantCollection    NVARCHAR(64)  NOT NULL DEFAULT N'public_questions',
        IndexedAt           DATETIME2     NULL,
        CreatedAt           DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME(),
        UpdatedAt           DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME(),
        CONSTRAINT UQ_VectorDocuments_Point UNIQUE (QdrantCollection, QdrantPointId),
        CONSTRAINT FK_VectorDocuments_PublicQuestion FOREIGN KEY (PublicQuestionId) REFERENCES PublicQuestions(Id)
    );

    CREATE INDEX IX_VectorDocuments_PublicQuestion
        ON VectorDocuments(PublicQuestionId, DocType);
END
GO

PRINT N'002_public_question_rag.sql 执行完成';
GO
