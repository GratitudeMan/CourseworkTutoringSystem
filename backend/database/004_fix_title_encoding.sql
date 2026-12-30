-- 修复已乱码的作业标题（执行时请加 -f 65001）
USE HomeworkTutor;
GO

UPDATE Homeworks
SET Title = N'数学练习册 P12'
WHERE Id = 1 AND Title LIKE N'%P12%';
GO

SELECT Id, Title, Status FROM Homeworks;
GO
