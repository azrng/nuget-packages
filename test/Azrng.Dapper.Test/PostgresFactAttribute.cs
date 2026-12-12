namespace Azrng.Dapper.Test;

internal sealed class PostgresFactAttribute : FactAttribute
{
    internal const string ConnectionVariable = "COMMON_DAPPER_TEST_CONNECTION";

    public PostgresFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(ConnectionVariable)))
        {
            Skip = $"请设置 {ConnectionVariable} 指向独立的 PostgreSQL 测试库。";
        }
    }
}
