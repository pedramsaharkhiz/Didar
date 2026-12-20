using Dapper;
using Microsoft.Data.SqlClient;

namespace Crm.Tests;

public static class TestData
{
    public static async Task<long> CreateContactAsync(string connectionString, int tenantId)
    {
        await using var connection = new SqlConnection(connectionString);
        return await connection.ExecuteScalarAsync<long>(
            "INSERT INTO dbo.cntContact (TenantId) OUTPUT INSERTED.Id VALUES (@TenantId)", new { TenantId = tenantId });
    }

    public static async Task<long> CountAsync(string connectionString, string sql, object? param = null)
    {
        await using var connection = new SqlConnection(connectionString);
        return await connection.ExecuteScalarAsync<long>(sql, param);
    }
}
