/* ============================================================================
   NEET BEE - test history: every submitted Performance Test and Mock Test, with each answer.
   The marks are worked out on the server from dbo.Questions answers (+4 correct, -1 wrong, 0 not attempted).
   Run after 039.  sqlcmd -S localhost -E -I -i 040_test_attempts.sql
   Safe to re-run.
   ========================================================================== */

USE NEET_BEE;
GO

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF OBJECT_ID(N'dbo.TestAttempts', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.TestAttempts
    (
        Id               INT           NOT NULL IDENTITY(1,1),
        UserId           INT           NOT NULL,
        TestType         VARCHAR(20)   NOT NULL,          -- 'Performance' or 'Mock'
        Scope            NVARCHAR(60)  NOT NULL,          -- "All Previous Papers", "2016 Paper"
        TotalQuestions   SMALLINT      NOT NULL,
        Attempted        SMALLINT      NOT NULL,
        Correct          SMALLINT      NOT NULL,
        Wrong            SMALLINT      NOT NULL,
        Score            INT           NOT NULL,
        MaxScore         INT           NOT NULL,
        DurationSeconds  INT           NOT NULL,
        SubmittedAt      DATETIME2(7)  NOT NULL CONSTRAINT DF_TestAttempts_SubmittedAt DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT PK_TestAttempts PRIMARY KEY CLUSTERED (Id),
        CONSTRAINT FK_TestAttempts_Users FOREIGN KEY (UserId) REFERENCES dbo.Users (Id) ON DELETE CASCADE,
        CONSTRAINT CK_TestAttempts_Type CHECK (TestType IN ('Performance', 'Mock')),
        CONSTRAINT CK_TestAttempts_Counts CHECK (Attempted = Correct + Wrong AND Attempted <= TotalQuestions)
    );
    CREATE INDEX IX_TestAttempts_User_Type ON dbo.TestAttempts (UserId, TestType, SubmittedAt DESC);
END;
GO

IF OBJECT_ID(N'dbo.TestAttemptAnswers', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.TestAttemptAnswers
    (
        Id             INT          NOT NULL IDENTITY(1,1),
        TestAttemptId  INT          NOT NULL,
        QuestionNumber SMALLINT     NOT NULL,          -- position in the test (1, 2, 3 ...)
        QuestionId     INT          NOT NULL,          -- dbo.Questions.Id
        Subject        NVARCHAR(20) NOT NULL,
        ChosenIndex    TINYINT      NULL,              -- 0 = A ... 3 = D; NULL = not attempted
        CorrectIndex   TINYINT      NOT NULL,
        IsCorrect      BIT          NOT NULL,
        CONSTRAINT PK_TestAttemptAnswers PRIMARY KEY CLUSTERED (Id),
        CONSTRAINT FK_TestAttemptAnswers_Attempts FOREIGN KEY (TestAttemptId) REFERENCES dbo.TestAttempts (Id) ON DELETE CASCADE,
        CONSTRAINT UQ_TestAttemptAnswers_Attempt_Number UNIQUE (TestAttemptId, QuestionNumber)
    );
END;
GO
