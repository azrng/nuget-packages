using Microsoft.AspNetCore.Http;
using Azrng.SettingConfig.Dto;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System.Text;
using Azrng.Dapper.Repository;

namespace Azrng.SettingConfig.Service;

/// <summary>
/// pgsql存储提供者
/// </summary>
internal class PgsqlDataSourceProvider : IDataSourceProvider
{
    private readonly DashboardOptions _options;
    private readonly IDapperRepository _dapperRepository;
    private readonly ILogger<PgsqlDataSourceProvider> _logger;
    private readonly IHttpContextAccessor _httpContext;

    public PgsqlDataSourceProvider(SettingDatabase database, IHttpContextAccessor httpContext,
        ILogger<PgsqlDataSourceProvider> logger,
        IOptions<DashboardOptions> options)
    {
        _dapperRepository = database.Repository;
        _httpContext = httpContext;
        _logger = logger;
        _options = options.Value;
    }

    public async Task<bool> InitAsync()
    {
        // 完整的模式不重复执行 DDL，旧版写死操作人的历史函数需要随初始化更新。
        const string checkExist = @"
SELECT EXISTS (
 SELECT 1 FROM pg_trigger t JOIN pg_proc f ON f.oid = t.tgfoid
 WHERE t.tgrelid = to_regclass(@mainTable) AND t.tgname = 'trigger_AddSystemConfigFlow'
 AND to_regclass(@historyTable) IS NOT NULL AND strpos(f.prosrc, 'NEW.update_user_id') > 0)";
        if (await _dapperRepository.ExecuteScalarAsync<bool>(checkExist, new
        {
            mainTable = $"{_options.DbSchema}.system_config",
            historyTable = $"{_options.DbSchema}.system_config_history"
        }))
            return true;

        // 同一批命令在隐式事务内执行，序列化多个实例的首次初始化。
        var sb = new StringBuilder($@"SELECT pg_advisory_xact_lock(hashtext('settingconfig:{_options.DbSchema}'));
CREATE SCHEMA IF NOT EXISTS {_options.DbSchema};");
        // 创建配置表
        sb.Append($@"create table if not exists {_options.DbSchema}.system_config
(
    id             serial         not null
            primary key,
    key            varchar(100)    not null,
    name           varchar(50)    not null,
    value          text            not null,
    description    text default '' not null,
    version        varchar(50)     not null,
    create_user_id varchar(50) default ''   not null,
    create_time    timestamp       not null,
    update_user_id varchar(50) default ''   not null,
    update_time    timestamp       not null,
    is_deleted     bool not null
);
comment on table {_options.DbSchema}.system_config is '系统配置表';
comment on column {_options.DbSchema}.system_config.id is '标识列';
comment on column {_options.DbSchema}.system_config.key is '配置key';
comment on column {_options.DbSchema}.system_config.name is '配置名';
comment on column {_options.DbSchema}.system_config.value is '配置值';
comment on column {_options.DbSchema}.system_config.description is '描述信息';
comment on column {_options.DbSchema}.system_config.version is '版本标识';
comment on column {_options.DbSchema}.system_config.create_user_id is '创建人ID';
comment on column {_options.DbSchema}.system_config.create_time is '创建时间';
comment on column {_options.DbSchema}.system_config.update_user_id is '更新人id';
comment on column {_options.DbSchema}.system_config.update_time is '更新时间';
comment on column {_options.DbSchema}.system_config.is_deleted is '是否删除';
create unique index if not exists system_config_key_uindex
    on {_options.DbSchema}.system_config (key);");
        // 创建配置历史表
        sb.Append($@"create table if not exists {_options.DbSchema}.system_config_history
(
    id             serial         not null
            primary key,
    key            varchar(100)    not null,
    value          text            not null,
    version        varchar(50)     not null,
    update_user_id varchar(50) default ''   not null,
    update_time    timestamp       not null
);

comment on table {_options.DbSchema}.system_config_history is '系统配置版本表';
comment on column {_options.DbSchema}.system_config_history.id is '标识列';
comment on column {_options.DbSchema}.system_config_history.key is '配置key';
comment on column {_options.DbSchema}.system_config_history.value is '配置值';
comment on column {_options.DbSchema}.system_config_history.version is '版本标识';
comment on column {_options.DbSchema}.system_config_history.update_user_id is '更新人id';
comment on column {_options.DbSchema}.system_config_history.update_time is '更新时间';");

        // 创建触发器
        sb.Append($@"DROP TRIGGER IF EXISTS ""trigger_AddSystemConfigFlow"" ON {_options.DbSchema}.system_config;

CREATE OR REPLACE FUNCTION {_options.DbSchema}.""func_addSystemConfigFlow""() RETURNS trigger AS $BODY$ BEGIN
        INSERT INTO {_options.DbSchema}.system_config_history (""key"",""value"",version,update_user_id,update_time)
        VALUES (OLD.key,OLD.value,OLD.version,NEW.update_user_id,CURRENT_TIMESTAMP);

    RETURN NEW;

END $BODY$ LANGUAGE plpgsql ;

CREATE TRIGGER ""trigger_AddSystemConfigFlow"" AFTER UPDATE OF ""value"" ON {_options.DbSchema}.system_config FOR EACH ROW
EXECUTE PROCEDURE {_options.DbSchema}.""func_addSystemConfigFlow""();");
        await _dapperRepository.ExecuteAsync(sb.ToString());
        return true;
    }

    private string FilteredConfigs => $@"
FROM {_options.DbSchema}.system_config config
WHERE config.is_deleted = false
  AND (@keyword IS NULL OR config.key LIKE @keyword OR config.name LIKE @keyword)
  AND (@version IS NULL OR config.version = @version)";

    private static string? Keyword(string? value) => string.IsNullOrWhiteSpace(value) ? null : $"%{value}%";

    public Task<List<GetSettingInfoDto>?> GetPageListAsync(int pageIndex, int pageSize, string? keyword,
                                                           string? version)
    {
        var sql = $@"SELECT config.id, config.key, config.name, config.value, config.description, config.version
{FilteredConfigs}
ORDER BY config.create_time DESC, config.id DESC LIMIT @limit OFFSET @offset";
        return _dapperRepository.QueryAsync<GetSettingInfoDto>(sql, new
        {
            keyword = Keyword(keyword),
            version = string.IsNullOrWhiteSpace(version) ? null : version,
            limit = pageSize,
            offset = (long)pageSize * (pageIndex - 1)
        });
    }

    public Task<int> GetConfigCount() => GetConfigCount(null, null);

    internal Task<int> GetConfigCount(string? keyword, string? version)
    {
        return _dapperRepository.ExecuteScalarAsync<int>("SELECT COUNT(*) " + FilteredConfigs, new
        {
            keyword = Keyword(keyword),
            version = string.IsNullOrWhiteSpace(version) ? null : version
        });
    }

    public async Task<GetConfigDetailsResult?> GetConfigDetails(int configId)
    {
        var sql = $@"
SELECT config.key, config.name, config.value, config.description, config.version, config.id
FROM {_options.DbSchema}.system_config config
WHERE config.is_deleted = false AND config.id = @configId";

        _logger.LogInformation("查询配置详情 SQL: {Sql}", sql);
        return await _dapperRepository.QueryFirstOrDefaultAsync<GetConfigDetailsResult>(sql, new { configId });
    }

    public async Task<GetConfigInfoDto?> GetConfigInfoAsync(int configId)
    {
        var sql = $"SELECT key, name,value FROM {_options.DbSchema}.system_config WHERE id = @id AND is_deleted = false";
        _logger.LogInformation("查询配置信息 SQL: {Sql}", sql);
        return await _dapperRepository.QueryFirstOrDefaultAsync<GetConfigInfoDto>(sql, new { id = configId });
    }

    public async Task<string> GetConfigKeyAsync(int configVersionId)
    {
        var sql = $"SELECT key FROM {_options.DbSchema}.system_config WHERE id = @id AND is_deleted = false";
        _logger.LogInformation("查询配置key SQL: {Sql}", sql);
        return await _dapperRepository.ExecuteScalarAsync<string>(sql, new { id = configVersionId });
    }

    public async Task<bool> UpdateConfigVersionAsync(int configId, string value, string description,
        string updateUserId)
    {
        var sql = $@"
UPDATE {_options.DbSchema}.system_config
SET value = @value,
    description = @description,
    update_time = @update_time,
    update_user_id = @update_user_id
WHERE id = @configId AND is_deleted = false";

        _logger.LogInformation("更新配置版本 SQL: {Sql}", sql);
        return await _dapperRepository.ExecuteAsync(sql,
            new
            {
                configId,
                value,
                description,
                update_time = DateTime.Now,
                update_user_id = updateUserId
            }) > 0;
    }

    public async Task<List<GetConfigVersionListResult>?> GetConfigHistoryListAsync(string key)
    {
        var sql = $@"
SELECT id AS hisoryId, key, value, version, update_time AS updateTime
FROM {_options.DbSchema}.system_config_history
WHERE key = @key
ORDER BY update_time DESC, id DESC";

        _logger.LogInformation("查询配置历史 SQL: {Sql}", sql);
        return await _dapperRepository.QueryAsync<GetConfigVersionListResult>(sql, new { key });
    }

    public async Task<GetConfigVersionListResult?> GetHistoryInfoAsync(int historyId)
    {
        var sql = $@"
SELECT id AS hisoryId, key, value, version, update_time AS updateTime
FROM {_options.DbSchema}.system_config_history
WHERE id = @historyId";

        _logger.LogInformation("查询历史记录详情 SQL: {Sql}", sql);
        return await _dapperRepository.QueryFirstOrDefaultAsync<GetConfigVersionListResult>(sql, new { historyId });
    }

    public async Task<bool> DeleteConfigAsync(int configId)
    {
        var sql = $"UPDATE {_options.DbSchema}.system_config SET is_deleted = true, update_time = now(), update_user_id = @userId WHERE id = @configId AND is_deleted = false";
        _logger.LogInformation("删除配置 SQL: {Sql}", sql);
        return await _dapperRepository.ExecuteAsync(sql, new { configId, userId = Operator }) > 0;
    }

    public async Task<bool> RestoreConfigAsync(int historyId)
    {
        var sql = $@"
UPDATE {_options.DbSchema}.system_config config
SET value = history.value, update_time = now(), update_user_id = @userId
FROM (SELECT key, value
      FROM {_options.DbSchema}.system_config_history
      WHERE id = @historyId) history
WHERE config.key = history.key AND config.is_deleted = false";

        _logger.LogInformation("还原配置 SQL: {Sql}", sql);
        return await _dapperRepository.ExecuteAsync(sql, new { historyId, userId = Operator }) > 0;
    }

    public async Task<string> GetConfigValueAsync(string key)
    {
        var sql = $@"
SELECT config.value
FROM {_options.DbSchema}.system_config config
WHERE config.is_deleted = false
  AND config.key = @key";

        _logger.LogInformation("查询配置值 SQL: {Sql}", sql);
        return await _dapperRepository.ExecuteScalarAsync<string>(sql, new { key });
    }

    public async Task<bool> UpdateConfigValueAsync(string key, string value, string? updateUserId = null)
    {
        var sql =
            $"update {_options.DbSchema}.system_config set value=@value,update_user_id=@update_user_id,update_time=@update_time where key=@key and is_deleted = false";
        return await _dapperRepository.ExecuteAsync(sql,
                   new
                   {
                       key,
                       value,
                       update_user_id = updateUserId ?? Operator,
                       update_time = DateTime.Now
                   }) >
               0;
    }

    public async Task<bool> AddConfigListAsync(List<AddSettingInfoDto> addSettingInfos)
    {
        if (addSettingInfos.Count == 0)
            return false;

        // 同一条语句处理批次内重复键和并发初始化，值通过数组参数传递。
        var sql = $@"INSERT INTO {_options.DbSchema}.system_config
(key, name, value, description, version, create_time, create_user_id, update_user_id, update_time, is_deleted)
SELECT k, n, v, d, ver, now(), @userId, @userId, now(), false
FROM unnest(@keys, @names, @values, @descriptions, @versions) AS items(k,n,v,d,ver)
ON CONFLICT (key) DO NOTHING";
        return await _dapperRepository.ExecuteAsync(sql, new
        {
            keys = addSettingInfos.Select(x => x.Key).ToArray(),
            names = addSettingInfos.Select(x => x.Name).ToArray(),
            values = addSettingInfos.Select(x => x.Value).ToArray(),
            descriptions = addSettingInfos.Select(x => x.Description).ToArray(),
            versions = addSettingInfos.Select(x => x.Version).ToArray(),
            userId = Operator
        }) > 0;
    }

    private string Operator => _httpContext.HttpContext.GetOperatorName();
}
