using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Azrng.Core.Enums;

namespace Azrng.Core.Helpers
{
    /// <summary>将本地日志按日期写入应用目录下的 logs 文件夹。日志方法仅入队，主动刷新可等待写入。</summary>
    public static class LocalLogHelper
    {
        private static readonly LocalLogWriter Writer = new LocalLogWriter(Path.Combine(AppContext.BaseDirectory, "logs"));
        private static readonly CancellationTokenSource ProcessorCts = new CancellationTokenSource();
        private static readonly TimeSpan ExitTimeout = TimeSpan.FromSeconds(5);
        private static Stopwatch? _shutdown;

        static LocalLogHelper()
        {
            AppDomain.CurrentDomain.ProcessExit += (_, _) => Stop();
            StartWorkers(Writer, ProcessorCts.Token);
        }

        private static void StartWorkers(LocalLogWriter writer, CancellationToken token)
        {
            // 首次写日志可能发生在请求中，常驻任务不能持有请求的执行上下文。
            if (ExecutionContext.IsFlowSuppressed())
            {
                Start();
                return;
            }

            using (ExecutionContext.SuppressFlow())
                Start();

            void Start()
            {
                _ = Task.Run(() => writer.RunAsync(token), token);
                _ = Task.Run(() => RunCleanupAsync(writer, token), token);
            }
        }

        internal static DateTime NextCleanup(DateTime now, int intervalDays)
        {
            var days = intervalDays <= 0 ? 7 : intervalDays;
            return now.Date.AddDays(days).AddHours(2);
        }

        private static async Task RunCleanupAsync(LocalLogWriter writer, CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    if (CoreGlobalConfig.IsClearLocalLog)
                        await writer.CleanupAsync(DateTime.Now, CoreGlobalConfig.LogRetentionDays).ConfigureAwait(false);

                    var next = NextCleanup(DateTime.Now, CoreGlobalConfig.CleanupInterval);
                    // 分段等待，避免多天间隔超过部分运行时的单次延时限制。
                    while (true)
                    {
                        var delay = next - DateTime.Now;
                        if (delay <= TimeSpan.Zero)
                            break;
                        await Task.Delay(delay > TimeSpan.FromDays(1) ? TimeSpan.FromDays(1) : delay, token)
                            .ConfigureAwait(false);
                    }
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception ex)
                {
                    await writer.ReportErrorAsync(ex).ConfigureAwait(false);
                    await Task.Delay(TimeSpan.FromMinutes(1), token).ConfigureAwait(false);
                }
            }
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

        /// <summary>按自定义分类入队，不经过级别过滤。进程退出时在剩余预算内尝试写入。</summary>
        public static void WriteMyLogs(string type, string logInfo)
        {
            Writer.Enqueue(DateTime.Now, type, logInfo);

            // 其他组件的退出回调可能晚于本组件执行，此时后台消费者已经停止。
            var shutdown = Volatile.Read(ref _shutdown);
            if (shutdown != null)
                FlushOnExit(shutdown);
        }

        /// <summary>按自定义分类记录日志，完成表示已尝试入队，等待写入请调用 FlushAsync。</summary>
        public static Task WriteMyLogsAsync(string type, string logInfo)
        {
            WriteMyLogs(type, logInfo);
            return Task.CompletedTask;
        }

        /// <summary>等待当前积压的日志写入文件。失败的批次留在队列中，供下一次刷新重试。</summary>
        /// <exception cref="IOException">文件写入重试后仍失败。</exception>
        /// <exception cref="UnauthorizedAccessException">日志目录或文件不可写。</exception>
        public static Task FlushAsync() => Writer.FlushAsync();

        private static void Stop()
        {
            var shutdown = Stopwatch.StartNew();
            Volatile.Write(ref _shutdown, shutdown);
            ProcessorCts.Cancel();
            FlushOnExit(shutdown);
        }

        private static void FlushOnExit(Stopwatch shutdown)
        {
            var remaining = ExitTimeout - shutdown.Elapsed;
            if (remaining <= TimeSpan.Zero)
                return;

            try
            {
                // 连同打开文件等同步操作一起放入后台，所有退出回调共用五秒等待预算。
                if (!Task.Run(FlushAsync).Wait(remaining))
                    Trace.TraceWarning("进程退出时本地日志未能在五秒内写完。");
            }
            catch (AggregateException ex)
            {
                Trace.TraceError($"进程退出时本地日志刷新失败：{ex.GetBaseException().GetType().Name}");
            }
        }
    }
}
