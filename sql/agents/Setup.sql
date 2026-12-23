-- Run only inside an isolated SQL Server 2025 lab database. The CLI wraps
-- schema and fixture creation in one transaction. Re-running init preserves reviews.
IF DB_NAME() <> N'SaturdayExportII' OR CONVERT(int, SERVERPROPERTY('ProductMajorVersion')) <> 17
    THROW 51100, 'Use a dedicated SQL Server 2025 SaturdayExportII database.', 1;
IF SCHEMA_ID(N'ii') IS NULL EXEC(N'CREATE SCHEMA ii AUTHORIZATION dbo');
IF OBJECT_ID(N'ii.Incident') IS NULL
BEGIN
    CREATE TABLE ii.Incident (
        Id bigint IDENTITY PRIMARY KEY, Scenario varchar(12) NOT NULL,
        QueryEmbedding vector(1024) NOT NULL, QueryText nvarchar(700) NOT NULL, ModelName varchar(80) NOT NULL,
        FactsJson nvarchar(max) NOT NULL CHECK (ISJSON(FactsJson) = 1),
        Choice nvarchar(80) NOT NULL, EligibleForReview bit NOT NULL,
        CreatedUtc datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME()
    );
    CREATE TABLE ii.Report (
        IncidentId bigint PRIMARY KEY REFERENCES ii.Incident(Id),
        Body nvarchar(max) NOT NULL CHECK (ISJSON(Body) = 1)
    );
    CREATE TABLE ii.Lesson (
        LessonName varchar(16) PRIMARY KEY, Revision int NOT NULL,
        Embedding vector(1024) NOT NULL, TeachingVector vector(2) NOT NULL,
        LessonText nvarchar(700) NOT NULL, ModelName varchar(80) NOT NULL, Advice nvarchar(500) NOT NULL,
        ReviewState varchar(12) NOT NULL CHECK (ReviewState IN ('pending','approved','retired')),
        ApprovedRun bigint NULL REFERENCES ii.Incident(Id)
    );
    CREATE TABLE ii.Review (
        ReviewId bigint IDENTITY PRIMARY KEY, LessonName varchar(16) NOT NULL REFERENCES ii.Lesson,
        Revision int NOT NULL, IncidentId bigint NOT NULL REFERENCES ii.Incident,
        Decision varchar(12) NOT NULL CHECK (Decision IN ('approved','retired')),
        ReviewedBy sysname NOT NULL DEFAULT ORIGINAL_LOGIN(),
        ReviewedUtc datetime2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
        UNIQUE (LessonName,Revision,IncidentId,Decision)
    );
    CREATE TABLE ii.ReviewedExample (
        LessonName varchar(16) NOT NULL REFERENCES ii.Lesson, Revision int NOT NULL,
        CaseId varchar(64) NOT NULL, Supports bit NOT NULL,
        Evidence nvarchar(360) NOT NULL, Reviewed bit NOT NULL DEFAULT 0,
        PRIMARY KEY (LessonName,Revision,CaseId)
    );
    INSERT ii.Lesson(LessonName,Revision,Embedding,LessonText,ModelName,TeachingVector,Advice,ReviewState) VALUES
        ('blocking',1,CAST(@blocking AS vector(1024)),@blockingText,@model,CAST('[0.8,0.6]' AS vector(2)),N'Inspect the lock owner and transaction age.','approved'),
        ('plan',1,CAST(@plan AS vector(1024)),@planText,@model,CAST('[1,0]' AS vector(2)),N'Check load order and replay the plan on a test copy.','pending');
    INSERT ii.ReviewedExample(LessonName,Revision,CaseId,Supports,Evidence,Reviewed) VALUES
        ('plan',1,'saturday',1,N'The plan changed and reads rose from 1.2M to 18M. Check the plan and load order.',1),
        ('plan',1,'today',0,N'The plan stayed the same and reads held at 1.2M. Look for other evidence.',1),
        ('blocking',1,'today',1,N'The export waited 18 minutes on session 142. Inspect the lock chain.',1),
        ('blocking',1,'saturday',0,N'The wait lasted four seconds and no blocker was identified.',1);
END;
