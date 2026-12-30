USE HomeworkTutor;
GO

IF COL_LENGTH('Homeworks', 'Subject') IS NULL
BEGIN
    ALTER TABLE Homeworks
        ADD Subject NVARCHAR(16) NOT NULL CONSTRAINT DF_Homeworks_Subject DEFAULT N'数学';
END
GO
