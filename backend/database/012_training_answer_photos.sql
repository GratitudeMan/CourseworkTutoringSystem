-- 训练作答：文本答案 + 应用题解题过程图
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

IF COL_LENGTH(N'dbo.TrainingPlanItems', N'StudentAnswer') IS NULL
BEGIN
    ALTER TABLE dbo.TrainingPlanItems ADD StudentAnswer NVARCHAR(500) NULL;
    PRINT N'TrainingPlanItems.StudentAnswer added';
END
GO

IF COL_LENGTH(N'dbo.TrainingPlanItems', N'AnswerImageKeysJson') IS NULL
BEGIN
    ALTER TABLE dbo.TrainingPlanItems ADD AnswerImageKeysJson NVARCHAR(2000) NULL;
    PRINT N'TrainingPlanItems.AnswerImageKeysJson added';
END
GO
