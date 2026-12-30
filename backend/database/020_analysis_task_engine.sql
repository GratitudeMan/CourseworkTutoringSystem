-- AnalysisTasks.Engine: 1=Cursor 2=Personal
IF COL_LENGTH(N'dbo.AnalysisTasks', N'Engine') IS NULL
BEGIN
    ALTER TABLE dbo.AnalysisTasks ADD Engine TINYINT NOT NULL
        CONSTRAINT DF_AnalysisTasks_Engine DEFAULT (1);
END
GO

IF COL_LENGTH(N'dbo.AnalysisTasks', N'EngineProvider') IS NULL
BEGIN
    ALTER TABLE dbo.AnalysisTasks ADD EngineProvider NVARCHAR(32) NULL;
END
GO

IF NOT EXISTS (
    SELECT 1 FROM sys.indexes
    WHERE name = N'IX_AnalysisTasks_Engine_Status_CreatedAt'
      AND object_id = OBJECT_ID(N'dbo.AnalysisTasks'))
BEGIN
    CREATE INDEX IX_AnalysisTasks_Engine_Status_CreatedAt
        ON dbo.AnalysisTasks (Engine, Status, CreatedAt);
END
GO
