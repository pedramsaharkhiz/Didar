IF OBJECT_ID('dbo.migBackfillCheckpoint') IS NULL
BEGIN
    CREATE TABLE dbo.migBackfillCheckpoint
    (
        Name      VARCHAR(100) NOT NULL CONSTRAINT PK_migBackfillCheckpoint PRIMARY KEY,
        LastId    BIGINT       NOT NULL,
        UpdatedAt DATETIME2(3) NOT NULL
    );
END
GO
