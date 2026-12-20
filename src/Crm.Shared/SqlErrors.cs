using Microsoft.Data.SqlClient;

namespace Crm.Shared;

public static class SqlErrors
{
    public static bool IsUniqueViolation(SqlException ex) => ex.Number is 2601 or 2627;
}
