using Azrng.DevLogDashboard.Models;
using Azrng.DevLogDashboard.Storage;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Azrng.DevLogDashboard.Background;

/// <summary>
/// 后台日志写入服务，负责从队列中批量读取日志并写入存储
/// </summary>
public class BackgroundLogWriter : BackgroundService
{
    private static readonly AsyncLocal<bool> WriterContext = new();
    internal static bool IsWriting => WriterContext.Value;

    private readonly IBackgroundLogQueue _queue;
    private readonly ILogStore _logStore;
    private readonly ILogger<BackgroundLogWriter> _logger;
    private readonly BackgroundLogWriterOptions _options;
    private const int MaxWriteFailures = 3;
    // 单个后台任务顺序执行正常写入和停机刷新，失败批次不放回可能已满的队列。
    private bool _initialized;
    private List<LogEntry>? _pendingBatch;
    private int _writeFailures;

    public BackgroundLogWriter(
        IBackgroundLogQueue queue,
        ILogStore logStore,
        ILogger<BackgroundLogWriter> logger,
        BackgroundLogWriterOptions options)
    {
        _queue = queue ?? throw new ArgumentNullException(nameof(queue));
        _logStore = logStore ?? throw new ArgumentNullException(nameof(logStore));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _options = options ?? throw new ArgumentNullException(nameof(options));
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // 仅标记后台任务的异步上下文，防止写入器及自定义存储的诊断日志再次入队。
        WriterContext.Value = true;
        _logger.LogInformation("Background log writer started.");

        try
        {
            await ProcessBatchesAsync(stoppingToken, flushing: false);
        }
        finally
        {
            // 宿主已取消正常写入，使用独立的停机预算继续处理未确认的批次。
            using var shutdown = new CancellationTokenSource(_options.ShutdownFlushTimeout);
            await ProcessBatchesAsync(shutdown.Token, flushing: true);
            if (shutdown.IsCancellationRequested)
            {
                _logger.LogError("日志刷新超时，当前批次未确认写入 {Count} 条，队列剩余 {Remaining} 条。",
                    _pendingBatch?.Count ?? 0, _queue.GetQueuedCount());
            }

            _logger.LogInformation("Background log writer stopped.");
        }
    }

    private async Task ProcessBatchesAsync(CancellationToken token, bool flushing)
    {
        try
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    if (_pendingBatch == null && flushing && _queue.GetQueuedCount() == 0)
                    {
                        return;
                    }

                    if (!_initialized)
                    {
                        await _logStore.InitializeAsync(token);
                        _initialized = true;
                    }

                    _pendingBatch ??= await _queue.DequeueBatchAsync(_options.BatchSize, token);
                    if (_pendingBatch.Count > 0)
                    {
                        var count = _pendingBatch.Count;
                        await _logStore.AddBatchAsync(_pendingBatch, token);
                        _pendingBatch = null;
                        _writeFailures = 0;
                        _logger.LogDebug("Persisted {Count} log entries.", count);
                        continue;
                    }

                    _pendingBatch = null;
                    if (flushing)
                    {
                        return;
                    }
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    // 取消不算写入失败，停机刷新时仍须优先处理当前批次。
                    return;
                }
                catch (Exception ex)
                {
                    if (_pendingBatch == null)
                    {
                        _logger.LogError(ex, "初始化日志存储或读取队列失败。");
                    }
                    else if (++_writeFailures >= MaxWriteFailures)
                    {
                        // 单个不可写入的批次不能永久阻塞后续日志。
                        _logger.LogError(ex, "日志批次连续失败 {Attempts} 次，未确认写入 {Count} 条，跳过该批次。",
                            _writeFailures, _pendingBatch.Count);
                        _pendingBatch = null;
                        _writeFailures = 0;
                        continue;
                    }
                    else
                    {
                        _logger.LogError(ex, "日志批次第 {Attempt} 次写入失败，将重试原批次。", _writeFailures);
                    }
                }

                await Task.Delay(_options.PollInterval, token);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // 等待重试时收到停机信号，保留当前批次。
        }
    }
}

/// <summary>
/// Options for background batch persistence.
/// </summary>
public class BackgroundLogWriterOptions
{
    /// <summary>
    /// Maximum number of entries written per batch.
    /// </summary>
    public int BatchSize { get; set; } = 100;

    /// <summary>
    /// 初始化或写入失败、队列返回空批次后再次尝试的间隔，默认一秒。
    /// </summary>
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Maximum time allowed for the shutdown flush before giving up.
    /// </summary>
    public TimeSpan ShutdownFlushTimeout { get; set; } = TimeSpan.FromSeconds(5);
}
