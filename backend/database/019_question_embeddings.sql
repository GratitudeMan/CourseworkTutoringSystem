-- QuestionEmbeddings: 本地题向量（兼容无 VECTOR 类型时用 nvarchar JSON）
IF OBJECT_ID(N'dbo.QuestionEmbeddings', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.QuestionEmbeddings
    (
        Id             BIGINT         NOT NULL IDENTITY(1, 1),
        SourceType     TINYINT        NOT NULL,
        SourceId       BIGINT         NOT NULL,
        Grade          TINYINT        NOT NULL CONSTRAINT DF_QuestionEmbeddings_Grade DEFAULT (5),
        QuestionType   TINYINT        NOT NULL CONSTRAINT DF_QuestionEmbeddings_QType DEFAULT (4),
        Subject        NVARCHAR(32)   NOT NULL CONSTRAINT DF_QuestionEmbeddings_Subject DEFAULT (N'数学'),
        ContentText    NVARCHAR(4000) NOT NULL,
        ContentHash    NVARCHAR(64)   NOT NULL,
        EmbeddingJson  NVARCHAR(MAX)  NOT NULL,
        PayloadJson    NVARCHAR(MAX)  NULL,
        CreatedAt      DATETIME2(7)   NOT NULL,
        UpdatedAt      DATETIME2(7)   NOT NULL,
        CONSTRAINT PK_QuestionEmbeddings PRIMARY KEY (Id)
    );

    CREATE UNIQUE INDEX IX_QuestionEmbeddings_ContentHash ON dbo.QuestionEmbeddings (ContentHash);
    CREATE INDEX IX_QuestionEmbeddings_Filter ON dbo.QuestionEmbeddings (Grade, QuestionType, Subject, Id DESC);
    CREATE INDEX IX_QuestionEmbeddings_Source ON dbo.QuestionEmbeddings (SourceType, SourceId);
END
GO
