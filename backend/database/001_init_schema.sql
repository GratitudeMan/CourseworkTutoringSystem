/*
  课业辅导系统 - SQL Server 初始化脚本
  目标：五年级数学 MVP，预留全年级扩展
  执行前请先创建数据库：CREATE DATABASE HomeworkTutor;
*/

USE HomeworkTutor;
GO

-- ============================================================
-- 用户与学生（MVP：1 家长 : 1 孩子）
-- ============================================================

CREATE TABLE Users (
    Id              BIGINT IDENTITY(1,1) PRIMARY KEY,
    OpenId          NVARCHAR(64)  NOT NULL,
    UnionId         NVARCHAR(64)  NULL,
    NickName        NVARCHAR(64)  NULL,
    AvatarUrl       NVARCHAR(512) NULL,
    Role            TINYINT       NOT NULL DEFAULT 1,  -- 1=家长 2=孩子操作端
    CreatedAt       DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME(),
    UpdatedAt       DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME(),
    CONSTRAINT UQ_Users_OpenId UNIQUE (OpenId)
);

CREATE TABLE Students (
    Id              BIGINT IDENTITY(1,1) PRIMARY KEY,
    UserId          BIGINT        NOT NULL,
    NickName        NVARCHAR(64)  NOT NULL,
    Grade           TINYINT       NOT NULL,            -- 1-9
    CurrentGradeFocus TINYINT     NOT NULL DEFAULT 5,  -- MVP 默认五年级
    CreatedAt       DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME(),
    UpdatedAt       DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME(),
    CONSTRAINT FK_Students_Users FOREIGN KEY (UserId) REFERENCES Users(Id),
    CONSTRAINT UQ_Students_UserId UNIQUE (UserId)        -- MVP 单孩子
);

-- ============================================================
-- 知识点树（全年级框架，MVP 内容优先 Grade 5）
-- ============================================================

CREATE TABLE KnowledgePoints (
    Id              BIGINT IDENTITY(1,1) PRIMARY KEY,
    Code            NVARCHAR(32)  NOT NULL,
    Name            NVARCHAR(128) NOT NULL,
    Subject         NVARCHAR(16)  NOT NULL DEFAULT N'数学',
    GradeMin        TINYINT       NOT NULL,
    GradeMax        TINYINT       NOT NULL,
    ParentId        BIGINT        NULL,
    SortOrder       INT           NOT NULL DEFAULT 0,
    IsActive        BIT           NOT NULL DEFAULT 1,
    CreatedAt       DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME(),
    CONSTRAINT UQ_KnowledgePoints_Code UNIQUE (Code),
    CONSTRAINT FK_KnowledgePoints_Parent FOREIGN KEY (ParentId) REFERENCES KnowledgePoints(Id)
);

-- ============================================================
-- 题库
-- ============================================================

CREATE TABLE QuestionBank (
    Id              BIGINT IDENTITY(1,1) PRIMARY KEY,
    Subject         NVARCHAR(16)  NOT NULL DEFAULT N'数学',
    Grade           TINYINT       NOT NULL,
    QuestionType    TINYINT       NOT NULL,  -- 1选择 2填空 3计算 4应用 5证明开放
    Stem            NVARCHAR(MAX) NOT NULL,
    OptionsJson     NVARCHAR(MAX) NULL,
    StandardAnswer  NVARCHAR(MAX) NULL,
    AnswerKeyPoints NVARCHAR(MAX) NULL,      -- 证明/开放题要点
    Difficulty      TINYINT       NOT NULL DEFAULT 3,  -- 1-5
    SourceType      TINYINT       NOT NULL DEFAULT 1,  -- 1母题 2AI变式
    SourceQuestionId BIGINT       NULL,
    ReviewStatus    TINYINT       NOT NULL DEFAULT 0,  -- 0待审 1通过 2拒绝
    CreatedAt       DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME(),
    UpdatedAt       DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME()
);

CREATE TABLE QuestionBankKnowledgePoints (
    QuestionBankId  BIGINT NOT NULL,
    KnowledgePointId BIGINT NOT NULL,
    PRIMARY KEY (QuestionBankId, KnowledgePointId),
    CONSTRAINT FK_QBKP_Question FOREIGN KEY (QuestionBankId) REFERENCES QuestionBank(Id),
    CONSTRAINT FK_QBKP_KnowledgePoint FOREIGN KEY (KnowledgePointId) REFERENCES KnowledgePoints(Id)
);

-- ============================================================
-- 作业与分析任务
-- ============================================================

CREATE TABLE Homeworks (
    Id              BIGINT IDENTITY(1,1) PRIMARY KEY,
    StudentId       BIGINT        NOT NULL,
    SourceType      TINYINT       NOT NULL,  -- 1练习册 2试卷 3课后题
    Title           NVARCHAR(128) NULL,
    Status          TINYINT       NOT NULL DEFAULT 0,  -- 0待处理 1处理中 2完成 3失败
    TotalQuestions  INT           NOT NULL DEFAULT 0,
    CorrectCount    INT           NOT NULL DEFAULT 0,
    WrongCount      INT           NOT NULL DEFAULT 0,
    SubmittedAt     DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME(),
    CompletedAt     DATETIME2     NULL,
    CreatedAt       DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME(),
    CONSTRAINT FK_Homeworks_Students FOREIGN KEY (StudentId) REFERENCES Students(Id)
);

CREATE TABLE HomeworkImages (
    Id              BIGINT IDENTITY(1,1) PRIMARY KEY,
    HomeworkId      BIGINT        NOT NULL,
    OssKey          NVARCHAR(512) NOT NULL,
    OssUrl          NVARCHAR(1024) NOT NULL,
    SortOrder       INT           NOT NULL DEFAULT 0,
    CreatedAt       DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME(),
    CONSTRAINT FK_HomeworkImages_Homeworks FOREIGN KEY (HomeworkId) REFERENCES Homeworks(Id)
);

CREATE TABLE AnalysisTasks (
    Id              BIGINT IDENTITY(1,1) PRIMARY KEY,
    HomeworkId      BIGINT        NOT NULL,
    Status          TINYINT       NOT NULL DEFAULT 0,  -- 0排队 1OCR 2判题 3诊断 4完成 5失败
    Progress        TINYINT       NOT NULL DEFAULT 0,  -- 0-100
    Stage           NVARCHAR(32)  NULL,
    ErrorMessage    NVARCHAR(1024) NULL,
    StartedAt       DATETIME2     NULL,
    CompletedAt     DATETIME2     NULL,
    CreatedAt       DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME(),
    CONSTRAINT FK_AnalysisTasks_Homeworks FOREIGN KEY (HomeworkId) REFERENCES Homeworks(Id)
);

-- ============================================================
-- 切题、作答、诊断
-- ============================================================

CREATE TABLE Questions (
    Id              BIGINT IDENTITY(1,1) PRIMARY KEY,
    HomeworkId      BIGINT        NOT NULL,
    QuestionNo      INT           NOT NULL,
    QuestionType    TINYINT       NOT NULL,
    Stem            NVARCHAR(MAX) NOT NULL,
    StudentAnswer   NVARCHAR(MAX) NULL,
    StandardAnswer  NVARCHAR(MAX) NULL,
    IsCorrect       BIT           NULL,                -- 证明题可为 NULL
    JudgeConfidence DECIMAL(5,4)  NULL,
    JudgeMode       TINYINT       NOT NULL DEFAULT 1,  -- 1自动 2AI预评 3人工确认
    ManualConfirmed BIT           NOT NULL DEFAULT 0,
    ImageRegionJson NVARCHAR(512) NULL,
    CreatedAt       DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME(),
    CONSTRAINT FK_Questions_Homeworks FOREIGN KEY (HomeworkId) REFERENCES Homeworks(Id)
);

CREATE TABLE QuestionKnowledgePoints (
    QuestionId      BIGINT NOT NULL,
    KnowledgePointId BIGINT NOT NULL,
    PRIMARY KEY (QuestionId, KnowledgePointId),
    CONSTRAINT FK_QKP_Question FOREIGN KEY (QuestionId) REFERENCES Questions(Id),
    CONSTRAINT FK_QKP_KnowledgePoint FOREIGN KEY (KnowledgePointId) REFERENCES KnowledgePoints(Id)
);

CREATE TABLE Diagnoses (
    Id              BIGINT IDENTITY(1,1) PRIMARY KEY,
    QuestionId      BIGINT        NOT NULL,
    ErrorType       TINYINT       NOT NULL,  -- 1概念 2计算 3审题 4方法 5步骤 6粗心 7混淆
    Summary         NVARCHAR(512) NOT NULL,
    DetailJson      NVARCHAR(MAX) NULL,
    Confidence      DECIMAL(5,4)  NULL,
    CreatedAt       DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME(),
    CONSTRAINT FK_Diagnoses_Questions FOREIGN KEY (QuestionId) REFERENCES Questions(Id)
);

CREATE TABLE WrongQuestions (
    Id              BIGINT IDENTITY(1,1) PRIMARY KEY,
    StudentId       BIGINT        NOT NULL,
    QuestionId      BIGINT        NOT NULL,
    HomeworkId      BIGINT        NOT NULL,
    ReviewStatus    TINYINT       NOT NULL DEFAULT 0,  -- 0未复习 1已复习 2已掌握
    NextReviewAt    DATETIME2     NULL,
    CreatedAt       DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME(),
    CONSTRAINT FK_WrongQuestions_Students FOREIGN KEY (StudentId) REFERENCES Students(Id),
    CONSTRAINT FK_WrongQuestions_Questions FOREIGN KEY (QuestionId) REFERENCES Questions(Id),
    CONSTRAINT FK_WrongQuestions_Homeworks FOREIGN KEY (HomeworkId) REFERENCES Homeworks(Id)
);

-- ============================================================
-- AI 对话讲解
-- ============================================================

CREATE TABLE ChatSessions (
    Id              BIGINT IDENTITY(1,1) PRIMARY KEY,
    QuestionId      BIGINT        NOT NULL,
    StudentId       BIGINT        NOT NULL,
    RoundCount      INT           NOT NULL DEFAULT 0,
    MaxRounds       INT           NOT NULL DEFAULT 10,
    Status          TINYINT       NOT NULL DEFAULT 1,  -- 1进行中 2结束
    CreatedAt       DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME(),
    UpdatedAt       DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME(),
    CONSTRAINT FK_ChatSessions_Questions FOREIGN KEY (QuestionId) REFERENCES Questions(Id),
    CONSTRAINT FK_ChatSessions_Students FOREIGN KEY (StudentId) REFERENCES Students(Id)
);

CREATE TABLE ChatMessages (
    Id              BIGINT IDENTITY(1,1) PRIMARY KEY,
    SessionId       BIGINT        NOT NULL,
    Role            TINYINT       NOT NULL,  -- 1用户 2助手 3系统
    Content         NVARCHAR(MAX) NOT NULL,
    TokenUsed       INT           NULL,
    CreatedAt       DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME(),
    CONSTRAINT FK_ChatMessages_Sessions FOREIGN KEY (SessionId) REFERENCES ChatSessions(Id)
);

-- ============================================================
-- 掌握度与训练包
-- ============================================================

CREATE TABLE MasteryRecords (
    Id              BIGINT IDENTITY(1,1) PRIMARY KEY,
    StudentId       BIGINT        NOT NULL,
    KnowledgePointId BIGINT       NOT NULL,
    Level           TINYINT       NOT NULL DEFAULT 1,  -- 1薄弱 2合格 3良好 4精通
    Score           DECIMAL(5,2)  NOT NULL DEFAULT 0,
    UpdatedAt       DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME(),
    CONSTRAINT UQ_Mastery_Student_KP UNIQUE (StudentId, KnowledgePointId),
    CONSTRAINT FK_Mastery_Students FOREIGN KEY (StudentId) REFERENCES Students(Id),
    CONSTRAINT FK_Mastery_KnowledgePoints FOREIGN KEY (KnowledgePointId) REFERENCES KnowledgePoints(Id)
);

CREATE TABLE TrainingPlans (
    Id              BIGINT IDENTITY(1,1) PRIMARY KEY,
    StudentId       BIGINT        NOT NULL,
    HomeworkId      BIGINT        NULL,
    Title           NVARCHAR(128) NOT NULL,
    TargetKnowledgePointsJson NVARCHAR(MAX) NULL,
    QuestionCount   INT           NOT NULL DEFAULT 0,
    CompletedCount  INT           NOT NULL DEFAULT 0,
    Status          TINYINT       NOT NULL DEFAULT 0,  -- 0待做 1进行中 2完成
    CreatedAt       DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME(),
    CompletedAt     DATETIME2     NULL,
    CONSTRAINT FK_TrainingPlans_Students FOREIGN KEY (StudentId) REFERENCES Students(Id),
    CONSTRAINT FK_TrainingPlans_Homeworks FOREIGN KEY (HomeworkId) REFERENCES Homeworks(Id)
);

CREATE TABLE TrainingPlanItems (
    Id              BIGINT IDENTITY(1,1) PRIMARY KEY,
    TrainingPlanId  BIGINT        NOT NULL,
    QuestionBankId  BIGINT        NOT NULL,
    SortOrder       INT           NOT NULL DEFAULT 0,
    IsCorrect       BIT           NULL,
    AnsweredAt      DATETIME2     NULL,
    CONSTRAINT FK_TrainingPlanItems_Plans FOREIGN KEY (TrainingPlanId) REFERENCES TrainingPlans(Id),
    CONSTRAINT FK_TrainingPlanItems_Questions FOREIGN KEY (QuestionBankId) REFERENCES QuestionBank(Id)
);

-- ============================================================
-- 周报与通知
-- ============================================================

CREATE TABLE WeeklyReports (
    Id              BIGINT IDENTITY(1,1) PRIMARY KEY,
    StudentId       BIGINT        NOT NULL,
    WeekStart       DATE          NOT NULL,
    WeekEnd         DATE          NOT NULL,
    HomeworkCount   INT           NOT NULL DEFAULT 0,
    WrongCount      INT           NOT NULL DEFAULT 0,
    TrainingCompleted INT         NOT NULL DEFAULT 0,
    WeakPointsJson  NVARCHAR(MAX) NULL,
    SummaryText     NVARCHAR(MAX) NULL,
    CreatedAt       DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME(),
    CONSTRAINT UQ_WeeklyReports_Student_Week UNIQUE (StudentId, WeekStart),
    CONSTRAINT FK_WeeklyReports_Students FOREIGN KEY (StudentId) REFERENCES Students(Id)
);

-- ============================================================
-- 索引
-- ============================================================

CREATE INDEX IX_Homeworks_StudentId_SubmittedAt ON Homeworks(StudentId, SubmittedAt DESC);
CREATE INDEX IX_Questions_HomeworkId ON Questions(HomeworkId);
CREATE INDEX IX_WrongQuestions_StudentId_CreatedAt ON WrongQuestions(StudentId, CreatedAt DESC);
CREATE INDEX IX_AnalysisTasks_Status ON AnalysisTasks(Status, CreatedAt);
CREATE INDEX IX_QuestionBank_Grade_Review ON QuestionBank(Grade, ReviewStatus, QuestionType);
CREATE INDEX IX_KnowledgePoints_GradeRange ON KnowledgePoints(GradeMin, GradeMax);

-- ============================================================
-- 五年级数学知识点种子数据（示例，可按教材继续扩充）
-- ============================================================

INSERT INTO KnowledgePoints (Code, Name, Subject, GradeMin, GradeMax, ParentId, SortOrder) VALUES
(N'MATH_G5_NUM', N'数与代数', N'数学', 5, 5, NULL, 1),
(N'MATH_G5_GEO', N'图形与几何', N'数学', 5, 5, NULL, 2),
(N'MATH_G5_STAT', N'统计与概率', N'数学', 5, 5, NULL, 3),
(N'MATH_G5_FRAC', N'分数加减法', N'数学', 5, 5, 1, 11),
(N'MATH_G5_DEC', N'小数乘除法', N'数学', 5, 5, 1, 12),
(N'MATH_G5_EQU', N'简易方程', N'数学', 5, 5, 1, 13),
(N'MATH_G5_VOL', N'长方体体积', N'数学', 5, 5, 2, 21),
(N'MATH_G5_LINE', N'图形的运动与位置', N'数学', 5, 5, 2, 22);

GO
