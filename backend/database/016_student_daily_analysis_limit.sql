-- Per-student daily limit for homework image/file analysis uploads.
IF COL_LENGTH(N'dbo.Students', N'DailyAnalysisLimit') IS NULL
BEGIN
    ALTER TABLE dbo.Students
        ADD DailyAnalysisLimit INT NOT NULL
            CONSTRAINT DF_Students_DailyAnalysisLimit DEFAULT (3);
END
GO

-- Daily usage counter (one row per student per calendar day, China time stored as DATE).
IF OBJECT_ID(N'dbo.StudentDailyAnalysisUsages', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.StudentDailyAnalysisUsages
    (
        StudentId   BIGINT         NOT NULL,
        UsageDate   DATE           NOT NULL,
        UploadCount INT            NOT NULL CONSTRAINT DF_SDAU_UploadCount DEFAULT (0),
        UpdatedAt   DATETIME2(7)   NOT NULL,
        CONSTRAINT PK_StudentDailyAnalysisUsages PRIMARY KEY (StudentId, UsageDate),
        CONSTRAINT FK_SDAU_Students FOREIGN KEY (StudentId) REFERENCES dbo.Students (Id)
    );
END
GO

-- Ensure existing students have the default limit.
UPDATE dbo.Students
SET DailyAnalysisLimit = 3
WHERE DailyAnalysisLimit IS NULL OR DailyAnalysisLimit <= 0;
GO
