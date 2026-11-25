using System;
using System.Collections.Concurrent;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Azrng.Core.Enums;

namespace Azrng.Core.Helpers
{
    /// <summary>
    /// 记录本地日志
    /// </summary>
    public static class LocalLogHelper
    {
        /// <summary>
        /// 队列
        /// </summary>
        private static readonly ConcurrentQueue<LogEntry> _logQueue = new ConcurrentQueue<LogEntry>();

        /// <summary>
        /// 队列唤醒阈值：超过该大小时释放信号让后台任务尽快刷盘（硬上限见 <see cref="MaxQueueHardLimit"/>）
        /// </summary>
        private static readonly int _maxQueueSize = 1000;

        /// <summary>
        /// 刷新间隔
        /// </summary>
        private static readonly TimeSpan _flushInterval = TimeSpan.FromSeconds(5);

        /// <summary>
        /// 当前队列中的日志数量
        /// </summary>
        private static int _queuedLogCount;

        /// <summary>
        /// 刷盘互斥锁
        /// </summary>
        private static readonly SemaphoreSlim _processSemaphore = new SemaphoreSlim(1, 1);

        /// <summary>
        /// 队列硬上限：达到后新日志直接丢弃并计数，防止磁盘长期不可写导致内存无界增长（宁可丢日志不可撑爆宿主）
        /// </summary>
        private const int MaxQueueHardLimit = 10000;

        /// <summary>
        /// 溢出丢弃计数（刷盘时输出一条汇总后清零）
        /// </summary>
        private static long _droppedLogCount;

        /// <summary>
        /// 后台处理唤醒信号：队列达到触发阈值时释放，避免只能等固定轮询间隔
        /// </summary>
        private static readonly SemaphoreSlim _processSignal = new SemaphoreSlim(0, 1);

        /// <summary>
        /// 后台处理任务取消源（进程退出时取消刷盘/清理循环，剩余日志由 ProcessExit 优雅刷盘兜底）
        /// </summary>
        private static readonly CancellationTokenSource _processorCts = new CancellationTokenSource();

        /// <summary>
        /// 清理日志的时间间隔（默认7天）
        /// </summary>
        private static TimeSpan CleanupInterval =>
            TimeSpan.FromDays(CoreGlobalConfig.CleanupInterval <= 0 ? 7 : CoreGlobalConfig.CleanupInterval);

        // 使用静态构造函数启动后台处理任务
        static LocalLogHelper()
        {
            StartBackgroundProcessor();
            AppDomain.CurrentDomain.ProcessExit += (_, _) =>
            {
                // 先把剩余队列刷完，再停掉后台循环；顺序不能反，否则丢日志
                FlushOnExit();
                _processorCts.Cancel();
            };

            if (CoreGlobalConfig.IsClearLocalLog)
                StartCleanupProcessor();
        }

        /// <summary>
        /// 启动后台处理任务：等待固定间隔或入队侧的唤醒信号，任一触发即刷盘
        /// </summary>
        private static void StartBackgroundProcessor()
        {
            var token = _processorCts.Token;
            _ = Task.Run(async () =>
            {
                while (!token.IsCancellationRequested)
                {
                    try
                    {
                        await _processSignal.WaitAsync(_flushInterval, token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }

                    await ProcessLogQueueAsync().ConfigureAwait(false);
                }
            }, token);
        }

        /// <summary>
        /// 启动日志清理任务
        /// </summary>
        private static void StartCleanupProcessor()
        {
            var token = _processorCts.Token;
            _ = Task.Run(async () =>
            {
                while (!token.IsCancellationRequested)
                {
                    try
                    {
                        await CleanupLogsAsync().ConfigureAwait(false);

                        // 等待到下一天的凌晨2点执行清理
                        var now = DateTime.Now;
                        var nextRun = now.Date.AddDays(1).AddHours(2);
                        var delay = nextRun - now;
                        await Task.Delay(delay, token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                    catch (Exception ex)
                    {
                        await LogErrorAsync(ex).ConfigureAwait(false);
                        try
                        {
                            await Task.Delay(CleanupInterval, token).ConfigureAwait(false);
                        }
                        catch (OperationCanceledException)
                        {
                            break;
                        }
                    }
                }
            }, token);
        }

        /// <summary>
        /// 记录Trace日志
        /// </summary>
        /// <param name="logInfo"></param>
        public static void LogTrace(string logInfo)
        {
            if (CoreGlobalConfig.MinimumLevel <= LogLevel.Trace)
                WriteMyLogs(nameof(LogLevel.Trace), logInfo);
        }

        /// <summary>
        /// 记录Debug日志
        /// </summary>
        /// <param name="logInfo"></param>
        public static void LogDebug(string logInfo)
        {
            if (CoreGlobalConfig.MinimumLevel <= LogLevel.Debug)
                WriteMyLogs(nameof(LogLevel.Debug), logInfo);
        }

        /// <summary>
        /// 记录Info日志
        /// </summary>
        /// <param name="logInfo"></param>
        public static void LogInformation(string logInfo)
        {
            if (CoreGlobalConfig.MinimumLevel <= LogLevel.Information)
                WriteMyLogs(nameof(LogLevel.Information), logInfo);
        }

        /// <summary>
        /// 记录Warning日志
        /// </summary>
        /// <param name="logInfo"></param>
        public static void LogWarning(string logInfo)
        {
            if (CoreGlobalConfig.MinimumLevel <= LogLevel.Warning)
                WriteMyLogs(nameof(LogLevel.Warning), logInfo);
        }

        /// <summary>
        /// 记录Error日志
        /// </summary>
        /// <param name="logInfo"></param>
        public static void LogError(string logInfo)
        {
            if (CoreGlobalConfig.MinimumLevel <= LogLevel.Error)
                WriteMyLogs(nameof(LogLevel.Error), logInfo);
        }

        /// <summary>
        /// 记录Critical日志
        /// </summary>
        /// <param name="logInfo"></param>
        public static void LogCritical(string logInfo)
        {
            if (CoreGlobalConfig.MinimumLevel <= LogLevel.Critical)
                WriteMyLogs(nameof(LogLevel.Critical), logInfo);
        }

        /// <summary>
        /// 记录Trace日志
        /// </summary>
        /// <param name="logInfo"></param>
        public static async Task LogTraceAsync(string logInfo)
        {
            if (CoreGlobalConfig.MinimumLevel <= LogLevel.Trace)
                await WriteMyLogsAsync(nameof(LogLevel.Trace), logInfo).ConfigureAwait(false);
        }

        /// <summary>
        /// 记录Debug日志
        /// </summary>
        /// <param name="logInfo"></param>
        public static async Task LogDebugAsync(string logInfo)
        {
            if (CoreGlobalConfig.MinimumLevel <= LogLevel.Debug)
                await WriteMyLogsAsync(nameof(LogLevel.Debug), logInfo).ConfigureAwait(false);
        }

        /// <summary>
        /// 记录Info日志
        /// </summary>
        /// <param name="logInfo"></param>
        public static async Task LogInformationAsync(string logInfo)
        {
            if (CoreGlobalConfig.MinimumLevel <= LogLevel.Information)
                await WriteMyLogsAsync(nameof(LogLevel.Information), logInfo).ConfigureAwait(false);
        }

        /// <summary>
        /// 记录Warning日志
        /// </summary>
        /// <param name="logInfo"></param>
        public static async Task LogWarningAsync(string logInfo)
        {
            if (CoreGlobalConfig.MinimumLevel <= LogLevel.Warning)
                await WriteMyLogsAsync(nameof(LogLevel.Warning), logInfo).ConfigureAwait(false);
        }

        /// <summary>
        /// 记录Error日志
        /// </summary>
        /// <param name="logInfo"></param>
        public static async Task LogErrorAsync(string logInfo)
        {
            if (CoreGlobalConfig.MinimumLevel <= LogLevel.Error)
                await WriteMyLogsAsync(nameof(LogLevel.Error), logInfo).ConfigureAwait(false);
        }

        /// <summary>
        /// 记录Critical日志
        /// </summary>
        /// <param name="logInfo"></param>
        public static async Task LogCriticalAsync(string logInfo)
        {
            if (CoreGlobalConfig.MinimumLevel <= LogLevel.Critical)
                await WriteMyLogsAsync(nameof(LogLevel.Critical), logInfo).ConfigureAwait(false);
        }

        /// <summary>
        /// 记录日志（同步入口，仅入队立即返回，不阻塞调用线程刷盘）
        /// </summary>
        /// <param name="type">日志归类</param>
        /// <param name="logInfo">日志内容</param>
        public static void WriteMyLogs(string type, string logInfo)
        {
            Enqueue(new LogEntry { Timestamp = DateTime.Now, Type = type, Message = logInfo });
        }

        /// <summary>
        /// 记录日志
        /// </summary>
        public static Task WriteMyLogsAsync(string type, string logInfo)
        {
            Enqueue(new LogEntry { Timestamp = DateTime.Now, Type = type, Message = logInfo });
            return Task.CompletedTask;
        }

        /// <summary>
        /// 入队：超过触发阈值时释放唤醒信号让后台任务尽快刷盘；达到硬上限时丢弃并计数
        /// </summary>
        private static void Enqueue(LogEntry logEntry)
        {
            // 先判上限再入队；检查与入队之间存在并发竞态，多线程同时通过检查时队列可能略超硬上限，
            // 因此这是"近似上限"而非精确保证，仅用于防止内存无界增长
            if (Volatile.Read(ref _queuedLogCount) >= MaxQueueHardLimit)
            {
                Interlocked.Increment(ref _droppedLogCount);
                return;
            }

            _logQueue.Enqueue(logEntry);
            Interlocked.Increment(ref _queuedLogCount);

            // 如果队列超过最大大小，唤醒后台立即处理（不在调用线程刷盘）
            if (Volatile.Read(ref _queuedLogCount) >= _maxQueueSize)
            {
                ReleaseProcessSignal();
            }
        }

        /// <summary>
        /// 释放唤醒信号；信号已被占用说明后台任务已被唤醒，无需重复释放
        /// </summary>
        private static void ReleaseProcessSignal()
        {
            try
            {
                _processSignal.Release();
            }
            catch (SemaphoreFullException)
            {
            }
        }

        /// <summary>
        /// 将当前队列中的日志立即写入文件
        /// </summary>
        public static Task FlushAsync()
        {
            return ProcessLogQueueAsync(true);
        }

        /// <summary>
        /// 获取日志文件地址
        /// </summary>
        /// <param name="logPath"></param>
        /// <param name="dateNow"></param>
        /// <returns></returns>
        private static string GetLogFilePath(string logPath, DateTime dateNow)
        {
            return Path.Combine(logPath, dateNow.ToString("yyyyMMdd") + ".log");
        }

        /// <summary>
        /// 处理日志队列
        /// </summary>
        private static async Task ProcessLogQueueAsync(bool waitForCompletion = false)
        {
            var entered = waitForCompletion
                ? await WaitForProcessingAsync()
                : await _processSemaphore.WaitAsync(0);

            if (!entered)
            {
                return;
            }

            try
            {
                if (Volatile.Read(ref _queuedLogCount) <= 0)
                {
                    return;
                }

                var logPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs");
                Directory.CreateDirectory(logPath);

                StreamWriter? sw = null;
                var currentLogFilePath = string.Empty;

                try
                {
                    while (_logQueue.TryDequeue(out var logEntry))
                    {
                        Interlocked.Decrement(ref _queuedLogCount);

                        var logFilePath = GetLogFilePath(logPath, logEntry.Timestamp);
                        if (sw == null ||
                            !string.Equals(currentLogFilePath, logFilePath, StringComparison.OrdinalIgnoreCase))
                        {
                            await FlushAndDisposeAsync(sw).ConfigureAwait(false);
                            sw = new StreamWriter(logFilePath, true, Encoding.UTF8, 8192);
                            currentLogFilePath = logFilePath;
                        }

                        var logMessage = FormatLogMessage(logEntry);
                        await sw.WriteLineAsync(logMessage).ConfigureAwait(false);
                    }

                    // 丢弃汇总：入队侧达到硬上限被丢弃的日志条数，避免静默丢失无从排查
                    var dropped = Interlocked.Exchange(ref _droppedLogCount, 0);
                    if (dropped > 0)
                    {
                        if (sw == null)
                        {
                            var todayPath = GetLogFilePath(logPath, DateTime.Now);
                            sw = new StreamWriter(todayPath, true, Encoding.UTF8, 8192);
                            currentLogFilePath = todayPath;
                        }

                        await sw.WriteLineAsync($"{DateTime.Now:yyyy-MM-dd HH:mm:ss} ==> Warning\t日志队列达到硬上限 {MaxQueueHardLimit}，期间丢弃 {dropped} 条日志").ConfigureAwait(false);
                    }
                }
                finally
                {
                    await FlushAndDisposeAsync(sw).ConfigureAwait(false);
                }
            }
            catch (Exception ex)
            {
                await LogErrorAsync(ex).ConfigureAwait(false);
            }
            finally
            {
                _processSemaphore.Release();
            }
        }

        private static async Task<bool> WaitForProcessingAsync()
        {
            await _processSemaphore.WaitAsync().ConfigureAwait(false);
            return true;
        }

        private static async Task FlushAndDisposeAsync(StreamWriter? writer)
        {
            if (writer == null)
            {
                return;
            }

            await writer.FlushAsync().ConfigureAwait(false);
            await writer.DisposeAsync().ConfigureAwait(false);
        }

        private static string FormatLogMessage(LogEntry entry)
        {
            return $"{entry.Timestamp:yyyy-MM-dd HH:mm:ss} ==> {entry.Type}\t{entry.Message}";
        }

        /// <summary>
        /// 异步记录错误日志
        /// </summary>
        private static async Task LogErrorAsync(Exception ex)
        {
            try
            {
                var logPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs");
                Directory.CreateDirectory(logPath);

                var errorLogPath = Path.Combine(logPath, "error.log");
                await using var sw = new StreamWriter(errorLogPath, true, Encoding.UTF8);
                await sw.WriteLineAsync($"{DateTime.Now:yyyy-MM-dd HH:mm:ss} ==> Error: {ex.Message}").ConfigureAwait(false);
                await sw.WriteLineAsync($"StackTrace: {ex.StackTrace}").ConfigureAwait(false);
            }
            catch
            {
                // 最后的防线，如果连错误日志都无法写入，则忽略
            }
        }

        /// <summary>
        /// 清理过期日志
        /// </summary>
        private static async Task CleanupLogsAsync()
        {
            try
            {
                var logPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs");
                if (!Directory.Exists(logPath))
                {
                    return;
                }

                var retentionDays = CoreGlobalConfig.LogRetentionDays <= 0 ? 7 : CoreGlobalConfig.LogRetentionDays;
                var cutoffDate = DateTime.Now.AddDays(-retentionDays);
                var directory = new DirectoryInfo(logPath);
                var logFiles = directory.GetFiles("*.log");

                foreach (var file in logFiles)
                {
                    try
                    {
                        if (file.LastWriteTime < cutoffDate)
                        {
                            // 如果文件正在被使用，等待文件释放
                            if (IsFileInUse(file.FullName))
                            {
                                continue;
                            }

                            file.Delete();
                            await LogInformationAsync($"已删除过期日志文件: {file.Name}").ConfigureAwait(false);
                        }
                    }
                    catch (Exception ex)
                    {
                        await LogErrorAsync(new Exception($"清理日志文件 {file.Name} 失败", ex)).ConfigureAwait(false);
                    }
                }

                // 压缩旧日志文件
                //await CompressOldLogsAsync(logPath, cutoffDate);
            }
            catch (Exception ex)
            {
                await LogErrorAsync(new Exception("执行日志清理任务时发生错误", ex)).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// 检查文件是否被占用
        /// </summary>
        private static bool IsFileInUse(string filePath)
        {
            try
            {
                using var stream = File.Open(filePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                return false;
            }
            catch (IOException)
            {
                return true;
            }
        }

        private static void FlushOnExit()
        {
            try
            {
                // 有界等待：磁盘 I/O 异常时不无限挂起进程退出流程
                FlushAsync().Wait(TimeSpan.FromSeconds(5));
            }
            catch
            {
                // 进程退出阶段不再向外抛出日志刷盘异常
            }
        }

        /// <summary>
        /// 记录日志实体类
        /// </summary>
        private class LogEntry
        {
            /// <summary>
            /// 时间戳
            /// </summary>
            public DateTime Timestamp { get; set; }

            /// <summary>
            /// 类型
            /// </summary>
            public string Type { get; set; } = string.Empty;

            /// <summary>
            /// 消息
            /// </summary>
            public string Message { get; set; } = string.Empty;
        }
    }
}
