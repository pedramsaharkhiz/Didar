IF COL_LENGTH('dbo.crmActivity', 'WebhookSent') IS NOT NULL
BEGIN
    ALTER TABLE dbo.crmActivity DROP CONSTRAINT IF EXISTS DF_crmActivity_WebhookSent;
    ALTER TABLE dbo.crmActivity DROP COLUMN WebhookSent;
END
GO

IF COL_LENGTH('dbo.crmActivity', 'NotificationCreated') IS NOT NULL
BEGIN
    ALTER TABLE dbo.crmActivity DROP CONSTRAINT IF EXISTS DF_crmActivity_NotificationCreated;
    ALTER TABLE dbo.crmActivity DROP COLUMN NotificationCreated;
END
GO
