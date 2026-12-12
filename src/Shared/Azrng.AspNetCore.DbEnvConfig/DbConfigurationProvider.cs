using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using System.Data;
using System.Data.Common;
using System.Text.Json;

namespace Azrng.AspNetCore.DbEnvConfig;

/// <summary>
/// 数据库配置提供程序
/// </summary>
public class DbConfigurationProvider : ConfigurationProvider, IDisposable
{
    private readonly DbConfigOptions _options;
    private readonly IScriptService _scriptService;
    private readonly ILogger _logger;

    // 刷新任务串行执行，数据库查询期间仍然可以读取上一个完整快照。
    private readonly object _loadLock = new();
    private readonly object _dataLock = new();

    private volatile bool _isDisposed;

    /// <summary>
    /// 后台轮询取消控制
    /// </summary>
    private readonly CancellationTokenSource? _reloadCts;
    private readonly Task? _reloadTask;

    public DbConfigurationProvider(DbConfigOptions options, IScriptService scriptService, ILogger? logger = null)
    {
        options.Normalize();
        _options = options;
        _scriptService = scriptService;
        _logger = logger ?? NullLogger.Instance;
        InitTable();

        if (options.ReloadOnChange)
        {
            _reloadCts = new CancellationTokenSource();
            _reloadTask = ReloadLoopAsync(_reloadCts.Token);
        }
    }

    public override void Load()
    {
        lock (_loadLock)
        {
            if (_isDisposed) return;
            var snapshot = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            try
            {
                DoLoad(snapshot);
            }
            catch (Exception ex) when (ex is DbException or TimeoutException)
            {
                _logger.LogError(ex, "{Provider} 加载配置失败，保留上一次的完整配置", nameof(DbConfigurationProvider));
                return;
            }

            lock (_dataLock)
            {
                if (_isDisposed || !Helper.IsChanged(Data, snapshot)) return;
                Data = snapshot;
            }
        }

        // 变更订阅者可能再次读取或刷新配置，通知必须在锁外触发。
        OnReload();
    }

    public override IEnumerable<string> GetChildKeys(IEnumerable<string> earlierKeys, string? parentPath)
    {
        lock (_dataLock) return base.GetChildKeys(earlierKeys, parentPath).ToArray();
    }

    public override bool TryGet(string key, out string? value)
    {
        lock (_dataLock) return base.TryGet(key, out value);
    }

    public override void Set(string key, string? value)
    {
        lock (_dataLock) base.Set(key, value);
    }

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// 释放资源
    /// </summary>
    /// <param name="disposing">为 true 表示由 Dispose 调用(释放托管资源);为 false 表示由终结器调用</param>
    protected virtual void Dispose(bool disposing)
    {
        lock (_dataLock)
        {
            if (_isDisposed) return;
            _isDisposed = true;
        }

        if (!disposing || _reloadCts is null) return;
        _reloadCts.Cancel();
        try
        {
            if (!_reloadTask!.Wait(TimeSpan.FromSeconds(5)))
                _logger.LogWarning("{Provider} 后台刷新未及时结束，丢弃本轮结果", nameof(DbConfigurationProvider));
        }
        finally
        {
            _reloadCts.Dispose();
        }
    }

    private async Task ReloadLoopAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(_options.ReloadInterval);
        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
            {
                try
                {
                    Load();
                }
                catch (Exception ex)
                {
                    if (cancellationToken.IsCancellationRequested) return;
                    // 单轮读取、解析或订阅回调失败均不能终止后续刷新。
                    _logger.LogError(ex, "{Provider} 本轮刷新异常，下个周期重试", nameof(DbConfigurationProvider));
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // 释放时停止轮询。
        }
    }

    private IDbConnection CreateConnection()
    {
        var factory = _options.CreateDbConnection
            ?? throw new InvalidOperationException("CreateDbConnection 工厂未设置");
        return factory()
            ?? throw new InvalidOperationException("CreateDbConnection 工厂返回了 null 连接");
    }

    private void DoLoad(IDictionary<string, string?> snapshot)
    {
        using var conn = CreateConnection();
        conn.Open();
        using var cmd = conn.CreateCommand();
        var selectScript =
            $"select {_options.ConfigKeyField},{_options.ConfigValueField} from {_options.FullTableName} where 1=1 {_options.FilterWhere}";
        if (_options.IsConsoleQueryLog)
            _logger.LogInformation("{Provider} query: {Script} {Time}", nameof(DbConfigurationProvider), selectScript, DateTime.Now);
        cmd.CommandText = selectScript;

        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            var name = reader.IsDBNull(0) ? null : reader.GetString(0);
            if (name is null)
            {
                _logger.LogWarning("{Provider}:配置key不能为null", nameof(DbConfigurationProvider));
                continue;
            }

            var value = reader.IsDBNull(1) ? null : reader.GetString(1);
            if (value is null)
            {
                continue;
            }

            value = value.Trim();

            // 数组和对象按配置路径展开。
            if (value.StartsWith('[') && value.EndsWith(']') || value.StartsWith('{') && value.EndsWith('}'))
            {
                TryLoadAsJson(snapshot, name, value);
            }
            else
            {
                snapshot[name] = value;
            }
        }
    }

    private void InitTable()
    {
        try
        {
            using var conn = CreateConnection();
            conn.Open();

            var initTableScript = _scriptService.GetInitTableScript(_options.TableName, _options.ConfigKeyField, _options.ConfigValueField,
                _options.Schema);
            if (!string.IsNullOrWhiteSpace(initTableScript))
            {
                using var cmd = conn.CreateCommand();
                cmd.CommandText = initTableScript;
                cmd.ExecuteNonQuery();
                _logger.LogInformation("{Provider} 初始化创建表脚本成功", nameof(DbConfigurationProvider));
            }

            var initDataScript = _scriptService.GetInitTableDataScript();
            if (!string.IsNullOrWhiteSpace(initDataScript))
            {
                using var countCmd = conn.CreateCommand();
                countCmd.CommandText = $"select count(*) from {_options.FullTableName}";
                var tableCount = Convert.ToInt32(countCmd.ExecuteScalar());
                if (tableCount == 0)
                {
                    using var cmd = conn.CreateCommand();
                    cmd.CommandText = initDataScript;
                    cmd.ExecuteNonQuery();
                    _logger.LogInformation("{Provider} 初始化数据脚本成功", nameof(DbConfigurationProvider));
                }
            }
        }
        catch (Exception ex) when (ex is DbException or TimeoutException)
        {
            _logger.LogError(ex, "{Provider} 初始化表/数据失败", nameof(DbConfigurationProvider));
        }
        catch (InvalidOperationException ex)
        {
            // 连接工厂配置错误、连接未正确打开等
            _logger.LogError(ex, "{Provider} 初始化表/数据失败(连接或配置错误)", nameof(DbConfigurationProvider));
        }
    }

    private static void LoadJsonElement(IDictionary<string, string?> snapshot, string name, JsonElement jsonRoot)
    {
        switch (jsonRoot.ValueKind)
        {
            case JsonValueKind.Array:
                {
                    var index = 0;
                    foreach (var item in jsonRoot.EnumerateArray())
                    {
                        // 数组下标作为配置路径的一部分。
                        var path = name + ConfigurationPath.KeyDelimiter + index;
                        LoadJsonElement(snapshot, path, item);
                        index++;
                    }

                    break;
                }
            case JsonValueKind.Object:
                {
                    foreach (var jsonObj in jsonRoot.EnumerateObject())
                    {
                        var pathOfObj = name + ConfigurationPath.KeyDelimiter + jsonObj.Name;
                        LoadJsonElement(snapshot, pathOfObj, jsonObj.Value);
                    }

                    break;
                }
            default:
                snapshot[name] = jsonRoot.GetValueForConfig();
                break;
        }
    }

    private static void TryLoadAsJson(IDictionary<string, string?> snapshot, string name, string value)
    {
        var jsonOptions = new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };
        try
        {
            using var document = JsonDocument.Parse(value, jsonOptions);
            LoadJsonElement(snapshot, name, document.RootElement);
        }
        catch (JsonException)
        {
            // 无效 JSON 仍按原始文本处理，避免输出可能包含凭据的配置值。
            snapshot[name] = value;
        }
    }
}
