using System.Data;
using Azrng.SettingConfig.Dto;
using Azrng.SettingConfig.Service;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Npgsql;
using Xunit;

namespace Azrng.SettingConfig.Test;

public sealed class PostgresConfigTests
{
    private const string ConnectionVariable = "AZRNG_SETTINGCONFIG_PG_CONN";

    // 必须显式提供专用测试库，使用随机模式隔离每次运行。
    private sealed class PostgresFactAttribute : FactAttribute
    {
        public PostgresFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(ConnectionVariable)))
                Skip = $"未配置 {ConnectionVariable}";
        }
    }

    [PostgresFact]
    public async Task InitializeSeedFilterUpdateRestoreAndDelete()
    {
        var connection = Environment.GetEnvironmentVariable(ConnectionVariable);
        var schema = $"setting_test_{Guid.NewGuid():N}";
        await using var db = new NpgsqlConnection(connection);
        await db.OpenAsync();
        var services = new ServiceCollection();
        services.AddLogging();
        var hostConnection = Mock.Of<IDbConnection>();
        services.AddSingleton(hostConnection);
        services.AddSettingConfig(o =>
        {
            o.DbConnectionString = connection;
            o.DbSchema = schema;
        });

        await using var provider = services.BuildServiceProvider();
        await using var first = provider.CreateAsyncScope();
        await using var second = provider.CreateAsyncScope();
        Assert.Same(hostConnection, first.ServiceProvider.GetRequiredService<IDbConnection>());
        var store = first.ServiceProvider.GetRequiredService<IDataSourceProvider>();
        var otherStore = second.ServiceProvider.GetRequiredService<IDataSourceProvider>();
        var external = first.ServiceProvider.GetRequiredService<IConfigExternalProvideService>();
        var service = first.ServiceProvider.GetRequiredService<IConfigSettingService>();

        try
        {
            await Task.WhenAll(store.InitAsync(), otherStore.InitAsync());
            Assert.True(await store.InitAsync());
            var seed = new List<AddSettingInfoDto>
            {
                new() { Key = "k_a", Name = "O'Brien", Description = "配置'说明", Value = "a'b", Version = "v1" },
                new() { Key = "k_b", Name = "其他", Value = "b", Version = "v2" },
                new() { Key = "other", Name = "其他", Value = "c", Version = "v1" }
            };
            var results = await Task.WhenAll(external.AddIfNotExistsAsync(seed), otherStore.AddConfigListAsync(seed));
            Assert.Single(results, ok => ok);
            Assert.False(await external.AddIfNotExistsAsync(seed));
            var all = await service.GetPageListAsync(new GetSettingPageListRequest());
            Assert.Equal(3, all.Total);
            Assert.Equal(3, all.Rows.Count());
            var page = await service.GetPageListAsync(new GetSettingPageListRequest { Keyword = "k_", Version = "v1" });
            var id = Assert.Single(page.Rows).Id;
            Assert.Equal(1, page.Total);
            Assert.Equal("a'b", await external.GetConfigContentAsync("k_a"));
            Assert.True(await external.UpdateConfigContentAsync("k_a", "更新", "operator"));
            Assert.Equal("更新", await external.GetConfigContentAsync("k_a"));
            var history = Assert.Single(await service.GetConfigHistoryListAsync("k_a"));
            Assert.Equal("a'b", history.Value);
            await using var audit = new NpgsqlCommand($"select update_user_id from {schema}.system_config_history", db);
            Assert.Equal("operator", await audit.ExecuteScalarAsync());

            Assert.True((await service.RestoreConfigAsync(history.HisoryId)).IsSuccess);
            Assert.Equal("a'b", await external.GetConfigContentAsync("k_a"));
            Assert.True((await service.UpdateConfigDetailsAsync(new UpdateConfigDetailsRequest
                { ConfigId = id, Description = "修改", Value = "页面更新" })).IsSuccess);
            Assert.Equal("页面更新", await external.GetConfigContentAsync("k_a"));
            Assert.True((await service.DeleteConfigAsync(id)).IsSuccess);
            Assert.Null(await external.GetConfigContentAsync("k_a", false));
            Assert.False((await service.DeleteConfigAsync(id)).IsSuccess);
            Assert.False(await external.UpdateConfigContentAsync("k_a", "无效"));
            Assert.False((await service.RestoreConfigAsync(history.HisoryId)).IsSuccess);
            Assert.Null(await store.GetConfigInfoAsync(id));

            await using var missing = new NpgsqlCommand($"DROP TABLE {schema}.system_config_history", db);
            await missing.ExecuteNonQueryAsync();
            Assert.True(await store.InitAsync());
            Assert.True(await external.UpdateConfigContentAsync("k_b", "new"));
            Assert.Single(await service.GetConfigHistoryListAsync("k_b"));
        }
        finally
        {
            // 仅释放本用例在专用库中创建的随机模式。
            await using var cleanup = new NpgsqlCommand($"DROP SCHEMA IF EXISTS {schema} CASCADE", db);
            await cleanup.ExecuteNonQueryAsync();
        }
    }
}
