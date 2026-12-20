IF OBJECT_ID('dbo.cntContact') IS NULL
BEGIN
    CREATE TABLE dbo.cntContact
    (
        Id             BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_cntContact PRIMARY KEY,
        TenantId       INT          NOT NULL,
        LastActivityAt DATETIME2(3) NULL
    );
END
GO

IF OBJECT_ID('dbo.crmActivity') IS NULL
BEGIN
    CREATE TABLE dbo.crmActivity
    (
        Id                  BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_crmActivity PRIMARY KEY,
        TenantId            INT           NOT NULL,
        ContactId           BIGINT        NOT NULL,
        Title               NVARCHAR(200) NOT NULL,
        CreatedAt           DATETIME2(3)  NOT NULL,
        WebhookSent         BIT NOT NULL CONSTRAINT DF_crmActivity_WebhookSent DEFAULT (0),
        NotificationCreated BIT NOT NULL CONSTRAINT DF_crmActivity_NotificationCreated DEFAULT (0)
    );
END
GO
