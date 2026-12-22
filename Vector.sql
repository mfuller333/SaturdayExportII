-- Optional SQL Server 2025 exercise. No persistent objects.
DECLARE @Question VECTOR(2) = '[1, 0]';
DECLARE @Lessons TABLE
(
    LessonName VARCHAR(20) PRIMARY KEY,
    Embedding  VECTOR(2) NOT NULL,
    Approved   BIT NOT NULL
);

INSERT INTO @Lessons (LessonName, Embedding, Approved)
VALUES ('plan',     '[1, 0]',     1),
       ('blocking', '[0.8, 0.6]', 1);

SELECT LessonName,
       1.0 - VECTOR_DISTANCE('cosine', Embedding, @Question) AS Similarity
FROM @Lessons
WHERE Approved = 1
ORDER BY Similarity DESC, LessonName;
