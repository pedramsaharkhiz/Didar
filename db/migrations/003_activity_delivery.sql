IF OBJECT_ID('dbo.crmActivityDelivery') IS NULL
BEGIN
    CREATE TABLE dbo.crmActivityDelivery
    (
        ActivityId    BIGINT         NOT NULL,
        Channel       VARCHAR(20)    NOT NULL,
        TenantId      INT            NOT NULL,
        Status        VARCHAR(20)    NOT NULL,
        Attempts      INT            NOT NULL CONSTRAINT DF_crmActivityDelivery_Attempts DEFAULT (0),
        NextAttemptAt DATETIME2(3)   NOT NULL CONSTRAINT DF_crmActivityDelivery_NextAttemptAt DEFAULT (SYSUTCDATETIME()),
        LastError     NVARCHAR(1000) NULL,
        CreatedAt     DATETIME2(3)   NOT NULL CONSTRAINT DF_crmActivityDelivery_CreatedAt DEFAULT (SYSUTCDATETIME()),
        CompletedAt   DATETIME2(3)   NULL,

        CONSTRAINT PK_crmActivityDelivery PRIMARY KEY (ActivityId, Channel),
        CONSTRAINT FK_crmActivityDelivery_Activity FOREIGN KEY (ActivityId) REFERENCES dbo.crmActivity (Id),
        CONSTRAINT CK_crmActivityDelivery_Channel CHECK (Channel IN ('Notification', 'Webhook')),
        CONSTRAINT CK_crmActivityDelivery_Status  CHECK (Status IN ('Pending', 'Succeeded', 'Failed', 'LegacySkipped'))
    );

    CREATE INDEX IX_crmActivityDelivery_Pending
        ON dbo.crmActivityDelivery (Channel, NextAttemptAt)
        WHERE Status = 'Pending';
END
GO
