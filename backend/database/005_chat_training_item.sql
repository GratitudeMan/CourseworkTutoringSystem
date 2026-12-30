-- ChatSessions: support training-plan items (靶向训练问 AI)
USE HomeworkTutor;
GO

IF COL_LENGTH('dbo.ChatSessions', 'TrainingPlanItemId') IS NULL
BEGIN
    ALTER TABLE dbo.ChatSessions ALTER COLUMN QuestionId BIGINT NULL;
    ALTER TABLE dbo.ChatSessions ADD TrainingPlanItemId BIGINT NULL;
    ALTER TABLE dbo.ChatSessions ADD CONSTRAINT FK_ChatSessions_TrainingPlanItems
        FOREIGN KEY (TrainingPlanItemId) REFERENCES dbo.TrainingPlanItems(Id);
    PRINT N'ChatSessions: added TrainingPlanItemId, QuestionId nullable';
END
ELSE
    PRINT N'ChatSessions TrainingPlanItemId already exists';
GO
