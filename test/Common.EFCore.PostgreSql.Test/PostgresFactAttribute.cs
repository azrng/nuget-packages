namespace Common.EFCore.PostgreSql.Test;

/// <summary>
/// 使用按 InitScript 初始化的独立测试库。只在多库测试时要求第二个连接串。
/// </summary>
internal sealed class PostgresFactAttribute : FactAttribute
{
    private const string Primary = "COMMON_EFCORE_PG_CONNECTION";
    private const string Secondary = "COMMON_EFCORE_PG_SECOND_CONNECTION";

    internal static string Connection => Environment.GetEnvironmentVariable(Primary) ?? string.Empty;
    internal static string SecondConnection => Environment.GetEnvironmentVariable(Secondary) ?? string.Empty;

    public PostgresFactAttribute(bool multiple = false)
    {
        if (string.IsNullOrWhiteSpace(Connection))
            Skip = $"未设置 {Primary}，跳过 PostgreSQL 实库测试";
        else if (multiple && string.IsNullOrWhiteSpace(SecondConnection))
            Skip = $"未设置 {Secondary}，跳过 PostgreSQL 双库测试";
    }
}
