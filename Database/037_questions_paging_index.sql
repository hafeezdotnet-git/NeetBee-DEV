/* ============================================================================
   NEET BEE - Index for the Voice Q&A and catalog paging query on dbo.Questions.
   The query filters on IsActive, Subject and ExamYear and sorts by ExamYear DESC, SourceRow.
   Without this index every page scans and sorts the whole table, which made the
   question catalog load slow. Safe to re-run. Run during a quiet period on a large table.
   ========================================================================== */

USE NEET_BEE;
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Questions_Active_Subject_Year_Row' AND object_id = OBJECT_ID('dbo.Questions'))
    CREATE NONCLUSTERED INDEX IX_Questions_Active_Subject_Year_Row
        ON dbo.Questions (IsActive, Subject, ExamYear DESC, SourceRow)
        INCLUDE (Topic, QuestionText, OptionA, OptionB, OptionC, OptionD, CorrectOption, Explanation);
GO
