/* ============================================================================
   NEET BEE - Study Planner.
   Tables : SyllabusChapters (chapter catalogue), StudyPlans, StudyPlanSubjects (chosen chapters),
            StudyPlanTasks, StudyPlanProgress (daily roll-up), StudyPlanWeeklyTargets,
            StudyPlanActivityHistory.
   Run after 037.  sqlcmd -S localhost -E -I -f 65001 -i 038_study_planner.sql
   Safe to re-run: tables are created once; catalogue rows are added only when missing.
   Re-run it after importing new questions: new dbo.Questions topics are added to the catalogue,
   so they can be chosen in the Planner and linked to the Question Bank.
   ========================================================================== */

USE NEET_BEE;
GO

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET NOCOUNT ON;
GO

/* ---------- Chapter catalogue (NEET syllabus, plus every topic found in dbo.Questions) ---------- */
IF OBJECT_ID(N'dbo.SyllabusChapters', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.SyllabusChapters
    (
        Id             INT            NOT NULL IDENTITY(1,1),
        Subject        NVARCHAR(20)   NOT NULL,
        ChapterName    NVARCHAR(200)  NOT NULL,
        ClassLevel     TINYINT        NULL,          -- 11, 12 or NULL (topic imported from dbo.Questions)
        EstimatedHours DECIMAL(5,1)   NOT NULL CONSTRAINT DF_SyllabusChapters_Hours DEFAULT (8),
        SortOrder      INT            NOT NULL CONSTRAINT DF_SyllabusChapters_SortOrder DEFAULT (500),
        IsEnabled      BIT            NOT NULL CONSTRAINT DF_SyllabusChapters_IsEnabled DEFAULT (1),
        CONSTRAINT PK_SyllabusChapters PRIMARY KEY CLUSTERED (Id),
        CONSTRAINT UQ_SyllabusChapters_Subject_Name UNIQUE (Subject, ChapterName),
        CONSTRAINT CK_SyllabusChapters_Subject CHECK (Subject IN (N'Biology', N'Chemistry', N'Physics')),
        CONSTRAINT CK_SyllabusChapters_Hours   CHECK (EstimatedHours BETWEEN 0.5 AND 100)
    );
END;
GO

MERGE dbo.SyllabusChapters AS target
USING (VALUES
    -- Physics, class 11
    (N'Physics', N'Units and Measurements', 11, 5.0, 101),
    (N'Physics', N'Motion in a Straight Line', 11, 7.0, 102),
    (N'Physics', N'Motion in a Plane', 11, 8.0, 103),
    (N'Physics', N'Laws of Motion', 11, 10.0, 104),
    (N'Physics', N'Work, Energy and Power', 11, 9.0, 105),
    (N'Physics', N'System of Particles and Rotational Motion', 11, 12.0, 106),
    (N'Physics', N'Gravitation', 11, 8.0, 107),
    (N'Physics', N'Mechanical Properties of Solids', 11, 5.0, 108),
    (N'Physics', N'Mechanical Properties of Fluids', 11, 7.0, 109),
    (N'Physics', N'Thermal Properties of Matter', 11, 6.0, 110),
    (N'Physics', N'Thermodynamics', 11, 8.0, 111),
    (N'Physics', N'Kinetic Theory', 11, 5.0, 112),
    (N'Physics', N'Oscillations', 11, 8.0, 113),
    (N'Physics', N'Waves', 11, 8.0, 114),
    -- Physics, class 12
    (N'Physics', N'Electric Charges and Fields', 12, 9.0, 121),
    (N'Physics', N'Electrostatic Potential and Capacitance', 12, 9.0, 122),
    (N'Physics', N'Current Electricity', 12, 10.0, 123),
    (N'Physics', N'Moving Charges and Magnetism', 12, 9.0, 124),
    (N'Physics', N'Magnetism and Matter', 12, 5.0, 125),
    (N'Physics', N'Electromagnetic Induction', 12, 8.0, 126),
    (N'Physics', N'Alternating Current', 12, 8.0, 127),
    (N'Physics', N'Electromagnetic Waves', 12, 4.0, 128),
    (N'Physics', N'Ray Optics and Optical Instruments', 12, 10.0, 129),
    (N'Physics', N'Wave Optics', 12, 7.0, 130),
    (N'Physics', N'Dual Nature of Radiation and Matter', 12, 6.0, 131),
    (N'Physics', N'Atoms', 12, 5.0, 132),
    (N'Physics', N'Nuclei', 12, 5.0, 133),
    (N'Physics', N'Semiconductor Electronics', 12, 8.0, 134),
    -- Chemistry, class 11
    (N'Chemistry', N'Some Basic Concepts of Chemistry', 11, 6.0, 201),
    (N'Chemistry', N'Structure of Atom', 11, 8.0, 202),
    (N'Chemistry', N'Classification of Elements and Periodicity in Properties', 11, 5.0, 203),
    (N'Chemistry', N'Chemical Bonding and Molecular Structure', 11, 10.0, 204),
    (N'Chemistry', N'Thermodynamics', 11, 8.0, 205),
    (N'Chemistry', N'Chemical Equilibrium', 11, 9.0, 206),
    (N'Chemistry', N'Redox Reactions', 11, 4.0, 207),
    (N'Chemistry', N'Organic Chemistry: Some Basic Principles and Techniques', 11, 10.0, 208),
    (N'Chemistry', N'Hydrocarbons', 11, 8.0, 209),
    -- Chemistry, class 12
    (N'Chemistry', N'Solutions', 12, 7.0, 221),
    (N'Chemistry', N'Electrochemistry', 12, 8.0, 222),
    (N'Chemistry', N'Chemical Kinetics', 12, 7.0, 223),
    (N'Chemistry', N'The p-Block Elements', 12, 10.0, 224),
    (N'Chemistry', N'The d- and f-Block Elements', 12, 7.0, 225),
    (N'Chemistry', N'Coordination Compounds', 12, 8.0, 226),
    (N'Chemistry', N'Haloalkanes and Haloarenes', 12, 7.0, 227),
    (N'Chemistry', N'Alcohols, Phenols and Ethers', 12, 7.0, 228),
    (N'Chemistry', N'Aldehydes, Ketones and Carboxylic Acids', 12, 9.0, 229),
    (N'Chemistry', N'Amines', 12, 6.0, 230),
    (N'Chemistry', N'Biomolecules', 12, 5.0, 231),
    -- Biology, class 11
    (N'Biology', N'The Living World', 11, 3.0, 301),
    (N'Biology', N'Biological Classification', 11, 6.0, 302),
    (N'Biology', N'Plant Kingdom', 11, 7.0, 303),
    (N'Biology', N'Animal Kingdom', 11, 9.0, 304),
    (N'Biology', N'Morphology of Flowering Plants', 11, 7.0, 305),
    (N'Biology', N'Anatomy of Flowering Plants', 11, 6.0, 306),
    (N'Biology', N'Structural Organisation in Animals', 11, 6.0, 307),
    (N'Biology', N'Cell: The Unit of Life', 11, 7.0, 308),
    (N'Biology', N'Biomolecules', 11, 7.0, 309),
    (N'Biology', N'Cell Cycle and Cell Division', 11, 6.0, 310),
    (N'Biology', N'Photosynthesis in Higher Plants', 11, 7.0, 311),
    (N'Biology', N'Respiration in Plants', 11, 6.0, 312),
    (N'Biology', N'Plant Growth and Development', 11, 5.0, 313),
    (N'Biology', N'Breathing and Exchange of Gases', 11, 5.0, 314),
    (N'Biology', N'Body Fluids and Circulation', 11, 6.0, 315),
    (N'Biology', N'Excretory Products and their Elimination', 11, 5.0, 316),
    (N'Biology', N'Locomotion and Movement', 11, 5.0, 317),
    (N'Biology', N'Neural Control and Coordination', 11, 6.0, 318),
    (N'Biology', N'Chemical Coordination and Integration', 11, 5.0, 319),
    -- Biology, class 12
    (N'Biology', N'Sexual Reproduction in Flowering Plants', 12, 7.0, 321),
    (N'Biology', N'Human Reproduction', 12, 7.0, 322),
    (N'Biology', N'Reproductive Health', 12, 4.0, 323),
    (N'Biology', N'Principles of Inheritance and Variation', 12, 10.0, 324),
    (N'Biology', N'Molecular Basis of Inheritance', 12, 10.0, 325),
    (N'Biology', N'Evolution', 12, 6.0, 326),
    (N'Biology', N'Human Health and Disease', 12, 6.0, 327),
    (N'Biology', N'Microbes in Human Welfare', 12, 4.0, 328),
    (N'Biology', N'Biotechnology: Principles and Processes', 12, 6.0, 329),
    (N'Biology', N'Biotechnology and its Applications', 12, 5.0, 330),
    (N'Biology', N'Organisms and Populations', 12, 6.0, 331),
    (N'Biology', N'Ecosystem', 12, 5.0, 332),
    (N'Biology', N'Biodiversity and Conservation', 12, 4.0, 333)
) AS source (Subject, ChapterName, ClassLevel, EstimatedHours, SortOrder)
ON target.Subject = source.Subject AND target.ChapterName = source.ChapterName
WHEN NOT MATCHED THEN
    INSERT (Subject, ChapterName, ClassLevel, EstimatedHours, SortOrder)
    VALUES (source.Subject, source.ChapterName, source.ClassLevel, source.EstimatedHours, source.SortOrder);
GO

-- Topics already in the Question Bank that the catalogue does not list yet (keeps the Planner linked to the questions).
IF OBJECT_ID(N'dbo.Questions', N'U') IS NOT NULL
    INSERT INTO dbo.SyllabusChapters (Subject, ChapterName, ClassLevel, EstimatedHours, SortOrder)
    SELECT DISTINCT q.Subject, LTRIM(RTRIM(q.Topic)), NULL, 6.0, 900
    FROM dbo.Questions q
    WHERE q.IsActive = 1
      AND q.Topic IS NOT NULL
      AND LEN(LTRIM(RTRIM(q.Topic))) > 0
      AND NOT EXISTS (SELECT 1 FROM dbo.SyllabusChapters c
                      WHERE c.Subject = q.Subject AND c.ChapterName = LTRIM(RTRIM(q.Topic)));
GO

/* ---------- Study plans: one active plan per member ---------- */
IF OBJECT_ID(N'dbo.StudyPlans', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.StudyPlans
    (
        Id                 INT           NOT NULL IDENTITY(1,1),
        UserId             INT           NOT NULL,
        Title              NVARCHAR(120) NOT NULL,
        ExamYear           SMALLINT      NOT NULL,
        StartDate          DATE          NOT NULL,
        TargetDate         DATE          NOT NULL,
        DailyStudyMinutes  SMALLINT      NOT NULL,
        StudyDaysMask      TINYINT       NOT NULL,   -- bit 0 = Sunday ... bit 6 = Saturday
        RevisionEveryDays  TINYINT       NOT NULL CONSTRAINT DF_StudyPlans_Revision DEFAULT (6),
        MockTestEveryDays  TINYINT       NOT NULL CONSTRAINT DF_StudyPlans_Mock     DEFAULT (14),
        FinalRevisionDays  SMALLINT      NOT NULL CONSTRAINT DF_StudyPlans_Final    DEFAULT (30),
        IsActive           BIT           NOT NULL CONSTRAINT DF_StudyPlans_IsActive DEFAULT (1),
        CreatedAt          DATETIME2(7)  NOT NULL CONSTRAINT DF_StudyPlans_CreatedAt DEFAULT (SYSUTCDATETIME()),
        UpdatedAt          DATETIME2(7)  NOT NULL CONSTRAINT DF_StudyPlans_UpdatedAt DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT PK_StudyPlans PRIMARY KEY CLUSTERED (Id),
        CONSTRAINT FK_StudyPlans_Users FOREIGN KEY (UserId) REFERENCES dbo.Users (Id) ON DELETE CASCADE,
        CONSTRAINT CK_StudyPlans_Dates   CHECK (TargetDate > StartDate),
        CONSTRAINT CK_StudyPlans_Minutes CHECK (DailyStudyMinutes BETWEEN 30 AND 960),
        CONSTRAINT CK_StudyPlans_Days    CHECK (StudyDaysMask BETWEEN 1 AND 127),
        CONSTRAINT CK_StudyPlans_Year    CHECK (ExamYear BETWEEN 2000 AND 2100)
    );
    CREATE UNIQUE INDEX UX_StudyPlans_User_Active ON dbo.StudyPlans (UserId) WHERE IsActive = 1;
    CREATE INDEX IX_StudyPlans_UserId ON dbo.StudyPlans (UserId);
END;
GO

/* ---------- Chapters chosen for a plan, with their status ---------- */
IF OBJECT_ID(N'dbo.StudyPlanSubjects', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.StudyPlanSubjects
    (
        Id                INT           NOT NULL IDENTITY(1,1),
        StudyPlanId       INT           NOT NULL,
        SyllabusChapterId INT           NOT NULL,
        Subject           NVARCHAR(20)  NOT NULL,
        ChapterName       NVARCHAR(200) NOT NULL,
        PlannedMinutes    INT           NOT NULL CONSTRAINT DF_StudyPlanSubjects_Planned DEFAULT (0),
        Status            VARCHAR(12)   NOT NULL CONSTRAINT DF_StudyPlanSubjects_Status DEFAULT ('NotStarted'),
        CompletedAt       DATETIME2(7)  NULL,
        SortOrder         INT           NOT NULL CONSTRAINT DF_StudyPlanSubjects_Sort DEFAULT (0),
        CONSTRAINT PK_StudyPlanSubjects PRIMARY KEY CLUSTERED (Id),
        CONSTRAINT FK_StudyPlanSubjects_Plans    FOREIGN KEY (StudyPlanId)       REFERENCES dbo.StudyPlans (Id) ON DELETE CASCADE,
        CONSTRAINT FK_StudyPlanSubjects_Chapters FOREIGN KEY (SyllabusChapterId) REFERENCES dbo.SyllabusChapters (Id),
        CONSTRAINT UQ_StudyPlanSubjects_Plan_Chapter UNIQUE (StudyPlanId, SyllabusChapterId),
        CONSTRAINT CK_StudyPlanSubjects_Status CHECK (Status IN ('NotStarted', 'InProgress', 'Completed'))
    );
END;
GO

/* ---------- Daily tasks ---------- */
IF OBJECT_ID(N'dbo.StudyPlanTasks', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.StudyPlanTasks
    (
        Id                  INT           NOT NULL IDENTITY(1,1),
        StudyPlanId         INT           NOT NULL,
        StudyPlanSubjectId  INT           NULL,
        TaskDate            DATE          NOT NULL,
        Subject             NVARCHAR(20)  NULL,
        Title               NVARCHAR(200) NOT NULL,
        TaskType            VARCHAR(12)   NOT NULL,
        DurationMinutes     SMALLINT      NOT NULL,
        IsCompleted         BIT           NOT NULL CONSTRAINT DF_StudyPlanTasks_Done DEFAULT (0),
        CompletedOn         DATE          NULL,          -- member's local date the task was ticked
        CompletedAt         DATETIME2(7)  NULL,
        Notes               NVARCHAR(500) NULL,
        IsAutoGenerated     BIT           NOT NULL CONSTRAINT DF_StudyPlanTasks_Auto DEFAULT (1),
        RescheduledFrom     DATE          NULL,
        SortOrder           SMALLINT      NOT NULL CONSTRAINT DF_StudyPlanTasks_Sort DEFAULT (0),
        CreatedAt           DATETIME2(7)  NOT NULL CONSTRAINT DF_StudyPlanTasks_CreatedAt DEFAULT (SYSUTCDATETIME()),
        UpdatedAt           DATETIME2(7)  NOT NULL CONSTRAINT DF_StudyPlanTasks_UpdatedAt DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT PK_StudyPlanTasks PRIMARY KEY CLUSTERED (Id),
        CONSTRAINT FK_StudyPlanTasks_Plans    FOREIGN KEY (StudyPlanId)        REFERENCES dbo.StudyPlans (Id) ON DELETE CASCADE,
        CONSTRAINT FK_StudyPlanTasks_Subjects FOREIGN KEY (StudyPlanSubjectId) REFERENCES dbo.StudyPlanSubjects (Id),
        CONSTRAINT CK_StudyPlanTasks_Type     CHECK (TaskType IN ('Study', 'Practice', 'Revision', 'MockTest', 'Audio', 'Custom')),
        CONSTRAINT CK_StudyPlanTasks_Duration CHECK (DurationMinutes BETWEEN 5 AND 600),
        CONSTRAINT CK_StudyPlanTasks_Subject  CHECK (Subject IS NULL OR Subject IN (N'Biology', N'Chemistry', N'Physics'))
    );
    CREATE INDEX IX_StudyPlanTasks_Plan_Date ON dbo.StudyPlanTasks (StudyPlanId, TaskDate) INCLUDE (IsCompleted, DurationMinutes, TaskType, Subject);
    CREATE INDEX IX_StudyPlanTasks_Plan_CompletedOn ON dbo.StudyPlanTasks (StudyPlanId, CompletedOn) WHERE IsCompleted = 1;
    CREATE INDEX IX_StudyPlanTasks_Subject ON dbo.StudyPlanTasks (StudyPlanSubjectId) WHERE StudyPlanSubjectId IS NOT NULL;
END;
GO

/* ---------- Daily roll-up: planned (by task date) and completed (by completion date) ---------- */
IF OBJECT_ID(N'dbo.StudyPlanProgress', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.StudyPlanProgress
    (
        Id               INT          NOT NULL IDENTITY(1,1),
        StudyPlanId      INT          NOT NULL,
        ProgressDate     DATE         NOT NULL,
        PlannedMinutes   INT          NOT NULL CONSTRAINT DF_StudyPlanProgress_Planned  DEFAULT (0),
        CompletedMinutes INT          NOT NULL CONSTRAINT DF_StudyPlanProgress_Done     DEFAULT (0),
        TasksPlanned     SMALLINT     NOT NULL CONSTRAINT DF_StudyPlanProgress_TPlanned DEFAULT (0),
        TasksCompleted   SMALLINT     NOT NULL CONSTRAINT DF_StudyPlanProgress_TDone    DEFAULT (0),
        UpdatedAt        DATETIME2(7) NOT NULL CONSTRAINT DF_StudyPlanProgress_UpdatedAt DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT PK_StudyPlanProgress PRIMARY KEY CLUSTERED (Id),
        CONSTRAINT FK_StudyPlanProgress_Plans FOREIGN KEY (StudyPlanId) REFERENCES dbo.StudyPlans (Id) ON DELETE CASCADE,
        CONSTRAINT UQ_StudyPlanProgress_Plan_Date UNIQUE (StudyPlanId, ProgressDate)
    );
END;
GO

/* ---------- Weekly targets (week starts on Monday) ---------- */
IF OBJECT_ID(N'dbo.StudyPlanWeeklyTargets', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.StudyPlanWeeklyTargets
    (
        Id               INT           NOT NULL IDENTITY(1,1),
        StudyPlanId      INT           NOT NULL,
        WeekStart        DATE          NOT NULL,
        TargetMinutes    INT           NOT NULL,
        TargetChapters   SMALLINT      NOT NULL CONSTRAINT DF_StudyPlanWeeklyTargets_Chapters DEFAULT (0),
        TargetMockTests  SMALLINT      NOT NULL CONSTRAINT DF_StudyPlanWeeklyTargets_Mocks    DEFAULT (0),
        TargetTasks      SMALLINT      NOT NULL CONSTRAINT DF_StudyPlanWeeklyTargets_Tasks    DEFAULT (0),
        Notes            NVARCHAR(300) NULL,
        UpdatedAt        DATETIME2(7)  NOT NULL CONSTRAINT DF_StudyPlanWeeklyTargets_UpdatedAt DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT PK_StudyPlanWeeklyTargets PRIMARY KEY CLUSTERED (Id),
        CONSTRAINT FK_StudyPlanWeeklyTargets_Plans FOREIGN KEY (StudyPlanId) REFERENCES dbo.StudyPlans (Id) ON DELETE CASCADE,
        CONSTRAINT UQ_StudyPlanWeeklyTargets_Plan_Week UNIQUE (StudyPlanId, WeekStart),
        CONSTRAINT CK_StudyPlanWeeklyTargets_Values CHECK (TargetMinutes >= 0 AND TargetChapters >= 0 AND TargetMockTests >= 0 AND TargetTasks >= 0)
    );
END;
GO

/* ---------- Activity history (audit trail shown in Progress) ---------- */
IF OBJECT_ID(N'dbo.StudyPlanActivityHistory', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.StudyPlanActivityHistory
    (
        Id           BIGINT        NOT NULL IDENTITY(1,1),
        StudyPlanId  INT           NOT NULL,
        TaskId       INT           NULL,          -- no FK: history is kept when a task is deleted
        ActivityType VARCHAR(30)   NOT NULL,
        Description  NVARCHAR(300) NOT NULL,
        ActivityDate DATE          NOT NULL,      -- member's local date
        CreatedAt    DATETIME2(7)  NOT NULL CONSTRAINT DF_StudyPlanActivity_CreatedAt DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT PK_StudyPlanActivityHistory PRIMARY KEY CLUSTERED (Id),
        CONSTRAINT FK_StudyPlanActivityHistory_Plans FOREIGN KEY (StudyPlanId) REFERENCES dbo.StudyPlans (Id) ON DELETE CASCADE
    );
    CREATE INDEX IX_StudyPlanActivityHistory_Plan_Created ON dbo.StudyPlanActivityHistory (StudyPlanId, CreatedAt DESC);
END;
GO
