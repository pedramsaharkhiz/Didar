IF OBJECT_ID('dbo.crmNotification') IS NULL
BEGIN
    CREATE TABLE dbo.crmNotification
    (
        Id         BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_crmNotification PRIMARY KEY,
        TenantId   INT           NOT NULL,
        ActivityId BIGINT        NOT NULL CONSTRAINT UX_crmNotification_ActivityId UNIQUE,
        ContactId  BIGINT        NOT NULL,
        Message    NVARCHAR(400) NOT NULL,
        CreatedAt  DATETIME2(3)  NOT NULL CONSTRAINT DF_crmNotification_CreatedAt DEFAULT (SYSUTCDATETIME())
    );
END
GO
