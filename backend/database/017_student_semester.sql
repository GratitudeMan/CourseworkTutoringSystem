-- Students.Semester：1=上学期，2=下学期（按中国大陆学制）
USE HomeworkTutor;
GO

IF COL_LENGTH('dbo.Students', 'Semester') IS NULL
BEGIN
    ALTER TABLE dbo.Students
        ADD Semester TINYINT NOT NULL
            CONSTRAINT DF_Students_Semester DEFAULT (1);
END
GO

-- 按当前月份回填（2–7 月视为下学期，其余为上学期）
UPDATE dbo.Students
SET Semester = CASE
    WHEN MONTH(SYSUTCDATETIME()) BETWEEN 2 AND 7 THEN 2
    ELSE 1
END
WHERE Semester IS NULL OR Semester = 0 OR Semester NOT IN (1, 2);
GO
