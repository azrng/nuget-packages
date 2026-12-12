namespace Azrng.DistributeLock.Pgsql.Test;

internal sealed class PostgresFactAttribute : FactAttribute
{
    public PostgresFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("AZRNG_LOCK_PG_CONN")))
            Skip = "请设置 AZRNG_LOCK_PG_CONN 指向独立的 Postgres 测试实例";
    }
}
