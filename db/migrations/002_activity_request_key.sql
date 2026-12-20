IF COL_LENGTH('dbo.crmActivity', 'RequestKey') IS NULL
    ALTER TABLE dbo.crmActivity ADD RequestKey NVARCHAR(100) NULL;
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = 'UX_crmActivity_Tenant_RequestKey'
                 AND object_id = OBJECT_ID('dbo.crmActivity'))
BEGIN
    IF CAST(SERVERPROPERTY('EngineEdition') AS INT) = 3
        EXEC('CREATE UNIQUE NONCLUSTERED INDEX UX_crmActivity_Tenant_RequestKey
              ON dbo.crmActivity (TenantId, RequestKey)
              WHERE RequestKey IS NOT NULL
              WITH (ONLINE = ON)');
    ELSE
        EXEC('CREATE UNIQUE NONCLUSTERED INDEX UX_crmActivity_Tenant_RequestKey
              ON dbo.crmActivity (TenantId, RequestKey)
              WHERE RequestKey IS NOT NULL');
END
GO
