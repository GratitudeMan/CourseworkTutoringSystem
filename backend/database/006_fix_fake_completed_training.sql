-- 将历史上「0 题却标完成」的假完成训练包改为已放弃
UPDATE TrainingPlans
SET Status = 3,
    CompletedAt = NULL
WHERE Status = 2
  AND CompletedCount = 0
  AND QuestionCount > 0;
