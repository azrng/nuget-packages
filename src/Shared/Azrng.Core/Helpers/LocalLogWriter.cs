using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Azrng.Core.Helpers
{
    /// <summary>单个日志目录的有界队列和串行写入器。</summary>
    internal sealed class LocalLogWriter
    {
        private const int Capacity = 10000;
        private const int WakeThreshold = 1000;
        private const int BatchSize = 500;
        private static readonly TimeSpan FlushInterval = TimeSpan.FromSeconds(5);
        private readonly string _directory;
        private readonly Queue<LogEntry> _queue = new Queue<LogEntry>();
        private readonly SemaphoreSlim _signal = new SemaphoreSlim(0, 1);
        private readonly SemaphoreSlim _writer = new SemaphoreSlim(1, 1);
        private long _dropped;

        internal LocalLogWriter(string directory)
        {
            _directory = directory;
        }

        internal void Enqueue(DateTime timestamp, string type, string message)
        {
            lock (_queue)
            {
                if (_queue.Count >= Capacity)
                {
                    _dropped++;
                    return;
                }

                _queue.Enqueue(new LogEntry(timestamp, type, message));
                // 只有生产者可以释放信号，锁内只在跨过阈值时唤醒一次。
                if (_queue.Count == WakeThreshold && _signal.CurrentCount == 0)
                    _signal.Release();
            }
        }

        internal async Task RunAsync(CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    await _signal.WaitAsync(FlushInterval, token).ConfigureAwait(false);
                    // 每批释放写锁，主动刷新无需等待生产者停止。
                    bool hasMore;
                    do
                    {
                        hasMore = await WritePendingAsync(false).ConfigureAwait(false);
                    } while (hasMore && !token.IsCancellationRequested);
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception ex)
                {
                    await ReportErrorAsync(ex).ConfigureAwait(false);
                }
            }
        }

        internal Task FlushAsync() => WritePendingAsync(true);

        private async Task<bool> WritePendingAsync(bool flushAll)
        {
            await _writer.WaitAsync().ConfigureAwait(false);
            try
            {
                // 只处理取得写锁时的快照，持续入队不会无限延长主动刷新。
                int remaining;
                lock (_queue)
                    remaining = _queue.Count;

                if (remaining == 0)
                    return false;

                var batch = new List<LogEntry>(Math.Min(remaining, BatchSize));
                do
                {
                    batch.Clear();
                    long dropped;
                    lock (_queue)
                    {
                        var day = _queue.Peek().Timestamp.Date;
                        foreach (var entry in _queue)
                        {
                            if (batch.Count >= BatchSize || batch.Count >= remaining || entry.Timestamp.Date != day)
                                break;
                            batch.Add(entry);
                        }

                        dropped = _dropped;
                    }

                    await WriteBatchAsync(batch, dropped).ConfigureAwait(false);

                    // 文件关闭成功才确认出队；写入失败时原顺序和溢出计数都保留。
                    lock (_queue)
                    {
                        for (var i = 0; i < batch.Count; i++)
                            _queue.Dequeue();
                        _dropped -= dropped;
                    }

                    remaining -= batch.Count;
                } while (flushAll && remaining > 0);

                return remaining > 0;
            }
            finally
            {
                _writer.Release();
            }
        }

        private async Task WriteBatchAsync(List<LogEntry> batch, long dropped)
        {
            var date = batch[0].Timestamp.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
            var path = Path.Combine(_directory, date + ".log");
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    Directory.CreateDirectory(_directory);
                    var writer = new StreamWriter(path, true, Encoding.UTF8, 8192);
                    await using (writer.ConfigureAwait(false))
                    {
                        foreach (var entry in batch)
                        {
                            var line = FormattableString.Invariant($"{entry.Timestamp:yyyy-MM-dd HH:mm:ss} ==> {entry.Type}\t{entry.Message}");
                            await writer.WriteLineAsync(line).ConfigureAwait(false);
                        }

                        if (dropped > 0)
                        {
                            var summary = FormattableString.Invariant($"{DateTime.Now:yyyy-MM-dd HH:mm:ss} ==> Warning\t日志队列达到硬上限 {Capacity}，期间丢弃 {dropped} 条日志");
                            await writer.WriteLineAsync(summary).ConfigureAwait(false);
                        }
                    }
                    return;
                }
                catch (IOException) when (attempt < 2)
                {
                    // 文件被其他进程短暂占用时有限退避，持续失败由下一轮处理。
                    await Task.Delay(50 * (attempt + 1)).ConfigureAwait(false);
                }
            }
        }

        internal async Task ReportErrorAsync(Exception error)
        {
            var message = FormattableString.Invariant($"{DateTime.Now:yyyy-MM-dd HH:mm:ss} ==> Error\t本地日志处理失败：{error.GetType().Name} ({error.HResult})");
            try
            {
                Directory.CreateDirectory(_directory);
                await File.AppendAllTextAsync(Path.Combine(_directory, "error.log"), message + Environment.NewLine, Encoding.UTF8)
                    .ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                // 日志目录不可用时不能再向原队列写入，避免递归。
                Trace.TraceError($"{message}，错误记录失败：{ex.GetType().Name}");
            }
        }

        internal async Task CleanupAsync(DateTime now, int retentionDays)
        {
            if (!Directory.Exists(_directory))
                return;

            var cutoff = now.AddDays(-(retentionDays > 0 ? retentionDays : 7));
            foreach (var file in new DirectoryInfo(_directory).EnumerateFiles("*.log"))
            {
                var name = Path.GetFileNameWithoutExtension(file.Name);
                if (!DateTime.TryParseExact(name, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
                    || day >= now.Date || file.LastWriteTime >= cutoff)
                    continue;

                try
                {
                    // 仅清理日期文件，跳过正在被使用的文件及其他组件的日志。
                    using (File.Open(file.FullName, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                    {
                    }
                    file.Delete();
                }
                catch (IOException ex)
                {
                    await ReportErrorAsync(ex).ConfigureAwait(false);
                }
                catch (UnauthorizedAccessException ex)
                {
                    await ReportErrorAsync(ex).ConfigureAwait(false);
                }
            }
        }

        private sealed class LogEntry
        {
            public LogEntry(DateTime timestamp, string type, string message)
            {
                Timestamp = timestamp;
                Type = type;
                Message = message;
            }

            public DateTime Timestamp { get; }
            public string Type { get; }
            public string Message { get; }
        }
    }
}
