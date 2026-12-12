using Azrng.DevLogDashboard.Models;
using Microsoft.Extensions.Logging;

namespace Azrng.DevLogDashboard.Storage;

/// <summary>
/// In-memory log storage with bounded queue and lightweight indexes.
/// </summary>
public class InMemoryLogStore : LogStoreBase
{
    private const string OrOperator = "or";
    private const string AndOperator = "and";

    private readonly Queue<LogEntry> _logs = new();
    private readonly Dictionary<string, LogEntry> _logsById = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<LogEntry>> _logsByRequestId = new(StringComparer.Ordinal);
    private readonly Dictionary<string, TraceInfo> _traceIndex = new(StringComparer.Ordinal);
    private readonly ReaderWriterLockSlim _lock = new(LockRecursionPolicy.NoRecursion);
    private readonly int _maxLogCount;

    private const int MaxPageSize = 500;

    public InMemoryLogStore(int maxLogCount = 10000)
    {
        _maxLogCount = maxLogCount > 0 ? maxLogCount : 10000;
    }

    public override Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        return Task.CompletedTask;
    }

    public override ValueTask AddBatchAsync(IEnumerable<LogEntry> entries, CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return ValueTask.FromCanceled(cancellationToken);
        }

        if (entries == null)
        {
            return ValueTask.CompletedTask;
        }

        _lock.EnterWriteLock();
        try
        {
            foreach (var entry in entries)
            {
                if (entry == null)
                {
                    continue;
                }

                _logs.Enqueue(entry);

                if (!string.IsNullOrEmpty(entry.Id))
                {
                    _logsById[entry.Id] = entry;
                }

                if (!string.IsNullOrEmpty(entry.RequestId))
                {
                    if (!_logsByRequestId.TryGetValue(entry.RequestId, out var requestLogs))
                    {
                        requestLogs = new List<LogEntry>();
                        _logsByRequestId[entry.RequestId] = requestLogs;
                    }

                    requestLogs.Add(entry);

                    if (!_traceIndex.TryGetValue(entry.RequestId, out var traceInfo))
                    {
                        traceInfo = new TraceInfo
                        {
                            RequestId = entry.RequestId
                        };
                        _traceIndex[entry.RequestId] = traceInfo;
                    }

                    traceInfo.LogCount++;
                    if (entry.Timestamp < traceInfo.FirstTimestamp)
                    {
                        traceInfo.FirstTimestamp = entry.Timestamp;
                    }

                    if (entry.Timestamp > traceInfo.LastTimestamp)
                    {
                        traceInfo.LastTimestamp = entry.Timestamp;
                    }

                    if (string.IsNullOrEmpty(traceInfo.RequestPath) && !string.IsNullOrEmpty(entry.RequestPath))
                    {
                        traceInfo.RequestPath = entry.RequestPath;
                    }

                    if (string.IsNullOrEmpty(traceInfo.RequestMethod) && !string.IsNullOrEmpty(entry.RequestMethod))
                    {
                        traceInfo.RequestMethod = entry.RequestMethod;
                    }

                    if (entry.ResponseStatusCode.HasValue)
                    {
                        traceInfo.ResponseStatusCode = entry.ResponseStatusCode.Value;
                    }

                    if (entry.Level >= LogLevel.Error)
                    {
                        traceInfo.HasError = true;
                    }
                }

                TrimExcessLogs();
            }
        }
        finally
        {
            _lock.ExitWriteLock();
        }

        return ValueTask.CompletedTask;
    }

    public override Task<List<LogEntry>> GetByRequestIdAsync(string requestId, CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromCanceled<List<LogEntry>>(cancellationToken);
        }

        if (string.IsNullOrEmpty(requestId))
        {
            return Task.FromResult(new List<LogEntry>());
        }

        _lock.EnterReadLock();
        try
        {
            if (!_logsByRequestId.TryGetValue(requestId, out var logs))
            {
                return Task.FromResult(new List<LogEntry>());
            }

            return Task.FromResult(logs.ToList());
        }
        finally
        {
            _lock.ExitReadLock();
        }
    }

    public override Task<PageResult<LogEntry>> QueryAsync(LogQuery query, CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromCanceled<PageResult<LogEntry>>(cancellationToken);
        }

        query ??= new LogQuery();

        var pageIndex = query.PageIndex <= 0 ? 1 : query.PageIndex;
        var pageSize = Math.Min(query.PageSize <= 0 ? 50 : query.PageSize, MaxPageSize);
        var skip = (long)(pageIndex - 1) * pageSize;

        LogEntry[] snapshot;
        _lock.EnterReadLock();
        try
        {
            // 锁内只复制候选记录，关键词匹配和排序期间允许继续写入日志。
            snapshot = GetCandidates(query);
        }
        finally
        {
            _lock.ExitReadLock();
        }

        var filtered = ApplyFilters(snapshot, query);
        var items = skip >= filtered.Length
            ? new List<LogEntry>()
            : GetPage(filtered, (int)skip, pageSize, query.OrderByTimeAscending);

        return Task.FromResult(PageResult<LogEntry>.Create(items, filtered.Length, pageIndex, pageSize));
    }

    private static List<LogEntry> GetPage(LogEntry[] logs, int skip, int pageSize, bool ascending)
    {
        // 先定位升序区间，再按展示方向取页，时间相同时倒序优先展示后入队的日志。
        var count = Math.Min(pageSize, logs.Length - skip);
        var start = ascending ? skip : logs.Length - skip - count;
        IEnumerable<LogEntry> ordered = logs;
        for (var i = 1; i < logs.Length; i++)
        {
            if (logs[i].Timestamp < logs[i - 1].Timestamp)
            {
                // 并发写入可能乱序，只有这时才需要按时间排序。
                ordered = logs.OrderBy(x => x.Timestamp);
                break;
            }
        }

        var items = ordered.Skip(start).Take(count).ToList();
        if (!ascending)
        {
            items.Reverse();
        }

        return items;
    }

    public override Task<List<TraceLogSummary>> GetTraceSummariesAsync(
        DateTime? startTime,
        DateTime? endTime,
        CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromCanceled<List<TraceLogSummary>>(cancellationToken);
        }

        _lock.EnterReadLock();
        try
        {
            var query = _traceIndex.Values.AsEnumerable();

            if (startTime.HasValue)
            {
                query = query.Where(x => x.LastTimestamp >= startTime.Value);
            }

            if (endTime.HasValue)
            {
                query = query.Where(x => x.FirstTimestamp <= endTime.Value);
            }

            var summaries = query
                .Select(x => new TraceLogSummary
                {
                    RequestId = x.RequestId,
                    LogCount = x.LogCount,
                    FirstTimestamp = x.FirstTimestamp,
                    LastTimestamp = x.LastTimestamp,
                    RequestPath = x.RequestPath,
                    RequestMethod = x.RequestMethod,
                    ResponseStatusCode = x.ResponseStatusCode,
                    HasError = x.HasError
                })
                .OrderByDescending(x => x.LastTimestamp)
                .Take(1000)
                .ToList();

            return Task.FromResult(summaries);
        }
        finally
        {
            _lock.ExitReadLock();
        }
    }

    private LogEntry[] GetCandidates(LogQuery query)
    {
        if (!string.IsNullOrEmpty(query.Id))
        {
            if (_logsById.TryGetValue(query.Id, out var log) &&
                (string.IsNullOrEmpty(query.RequestId) || log.RequestId == query.RequestId))
            {
                return new[] { log };
            }

            return Array.Empty<LogEntry>();
        }

        if (!string.IsNullOrEmpty(query.RequestId))
        {
            return _logsByRequestId.TryGetValue(query.RequestId, out var requestLogs)
                ? requestLogs.ToArray()
                : Array.Empty<LogEntry>();
        }

        return _logs.ToArray();
    }

    private static LogEntry[] ApplyFilters(LogEntry[] snapshot, LogQuery query)
    {
        IEnumerable<LogEntry> filtered = snapshot;
        if (query.StartTime.HasValue)
        {
            filtered = filtered.Where(x => x.Timestamp >= query.StartTime.Value);
        }

        if (query.EndTime.HasValue)
        {
            filtered = filtered.Where(x => x.Timestamp <= query.EndTime.Value);
        }

        if (query.MinLevel.HasValue)
        {
            filtered = filtered.Where(x => x.Level >= query.MinLevel.Value);
        }

        if (!string.IsNullOrEmpty(query.Source))
        {
            filtered = filtered.Where(x => x.Source == query.Source);
        }

        if (!string.IsNullOrEmpty(query.Application))
        {
            filtered = filtered.Where(x => x.Application == query.Application);
        }

        if (!string.IsNullOrEmpty(query.Keyword))
        {
            filtered = ApplyKeywordFilter(filtered, query.Keyword);
        }

        return filtered as LogEntry[] ?? filtered.ToArray();
    }

    private static IEnumerable<LogEntry> ApplyKeywordFilter(IEnumerable<LogEntry> logs, string keyword)
    {
        keyword = keyword.Trim();
        if (string.IsNullOrEmpty(keyword))
        {
            return logs;
        }

        var groups = SplitByLogicalOperator(keyword, OrOperator)
            .Select(group => SplitByLogicalOperator(group, AndOperator)
                .Select(BuildCondition)
                .ToArray())
            .Where(group => group.Length > 0)
            .ToArray();

        if (groups.Length == 0)
        {
            return logs;
        }

        return logs.Where(log => groups.Any(group => group.All(matches => matches(log))));
    }

    private static Func<LogEntry, bool> BuildCondition(string condition)
    {
        // 每个条件只解析一次，避免逐条日志重复拆分字段和值。
        const string likeToken = " like ";
        var index = condition.IndexOf(likeToken, StringComparison.OrdinalIgnoreCase);
        var exactMatch = index < 0;
        if (exactMatch)
        {
            index = condition.IndexOf('=');
        }

        if (index < 0)
        {
            return log => log.Message?.Contains(condition, StringComparison.OrdinalIgnoreCase) == true;
        }

        var field = condition[..index].Trim();
        var valueStart = index + (exactMatch ? 1 : likeToken.Length);
        var value = condition[valueStart..].Trim().Trim('"', '\'');
        var readField = GetFieldSelector(field);
        return log =>
        {
            var text = readField(log);
            return !string.IsNullOrEmpty(text) && (exactMatch
                ? text.Equals(value, StringComparison.OrdinalIgnoreCase)
                : text.Contains(value, StringComparison.OrdinalIgnoreCase));
        };
    }

    private static Func<LogEntry, string?> GetFieldSelector(string field)
    {
        return field.ToLowerInvariant() switch
        {
            "message" => log => log.Message,
            "source" => log => log.Source,
            "requestid" => log => log.RequestId,
            "requestpath" => log => log.RequestPath,
            "requestmethod" => log => log.RequestMethod,
            "level" => log => log.Level.ToString(),
            "exception" => log => log.Exception,
            "stacktrace" => log => log.StackTrace,
            "application" => log => log.Application,
            "logger" => log => log.Logger,
            "actionid" => log => log.ActionId,
            "actionname" => log => log.ActionName,
            "environment" => log => log.Environment,
            "machinename" => log => log.MachineName,
            _ => log => log.Properties.TryGetValue(field, out var value)
                ? value?.ToString()
                : log.Properties.FirstOrDefault(p => p.Key.Equals(field, StringComparison.OrdinalIgnoreCase)).Value?.ToString()
        };
    }

    private static IEnumerable<string> SplitByLogicalOperator(string input, string operatorToken)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            yield break;
        }

        var segmentStart = 0;
        var inQuotes = false;
        char quoteChar = default;

        for (var i = 0; i < input.Length; i++)
        {
            var current = input[i];

            if (inQuotes)
            {
                if (current == quoteChar && !IsEscaped(input, i))
                {
                    inQuotes = false;
                }

                continue;
            }

            if (current is '"' or '\'')
            {
                inQuotes = true;
                quoteChar = current;
                continue;
            }

            if (!IsLogicalOperatorAt(input, i, operatorToken))
            {
                continue;
            }

            var segment = input[segmentStart..i].Trim();
            if (!string.IsNullOrEmpty(segment))
            {
                yield return segment;
            }

            i += operatorToken.Length - 1;
            segmentStart = i + 1;
        }

        var trailingSegment = input[segmentStart..].Trim();
        if (!string.IsNullOrEmpty(trailingSegment))
        {
            yield return trailingSegment;
        }
    }

    private static bool IsLogicalOperatorAt(string input, int index, string operatorToken)
    {
        if (index < 0 || index + operatorToken.Length > input.Length)
        {
            return false;
        }

        if (!input.AsSpan(index, operatorToken.Length).Equals(operatorToken, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var beforeIndex = index - 1;
        var afterIndex = index + operatorToken.Length;
        var hasBoundaryBefore = beforeIndex >= 0 && char.IsWhiteSpace(input[beforeIndex]);
        var hasBoundaryAfter = afterIndex < input.Length && char.IsWhiteSpace(input[afterIndex]);

        return hasBoundaryBefore && hasBoundaryAfter;
    }

    private static bool IsEscaped(string input, int index)
    {
        var slashCount = 0;
        for (var i = index - 1; i >= 0 && input[i] == '\\'; i--)
        {
            slashCount++;
        }

        return slashCount % 2 == 1;
    }

    private void TrimExcessLogs()
    {
        while (_logs.Count > _maxLogCount)
        {
            var removed = _logs.Dequeue();

            if (!string.IsNullOrEmpty(removed.Id)
                && _logsById.TryGetValue(removed.Id, out var indexed)
                && ReferenceEquals(indexed, removed))
            {
                _logsById.Remove(removed.Id);
            }

            if (!string.IsNullOrEmpty(removed.RequestId)
                && _logsByRequestId.TryGetValue(removed.RequestId, out var requestLogs))
            {
                requestLogs.Remove(removed);
                if (requestLogs.Count == 0)
                {
                    _logsByRequestId.Remove(removed.RequestId);
                    _traceIndex.Remove(removed.RequestId);
                }
                else if (_traceIndex.TryGetValue(removed.RequestId, out var traceInfo))
                {
                    RecomputeTraceInfo(traceInfo, requestLogs);
                }
            }
        }
    }

    private static void RecomputeTraceInfo(TraceInfo traceInfo, List<LogEntry> requestLogs)
    {
        traceInfo.LogCount = requestLogs.Count;
        traceInfo.FirstTimestamp = DateTime.MaxValue;
        traceInfo.LastTimestamp = DateTime.MinValue;
        traceInfo.RequestPath = null;
        traceInfo.RequestMethod = null;
        traceInfo.ResponseStatusCode = null;
        traceInfo.HasError = false;

        foreach (var log in requestLogs)
        {
            if (log == null)
            {
                continue;
            }

            if (log.Timestamp < traceInfo.FirstTimestamp)
            {
                traceInfo.FirstTimestamp = log.Timestamp;
            }

            if (log.Timestamp > traceInfo.LastTimestamp)
            {
                traceInfo.LastTimestamp = log.Timestamp;
                if (log.ResponseStatusCode.HasValue)
                {
                    traceInfo.ResponseStatusCode = log.ResponseStatusCode.Value;
                }
            }

            if (string.IsNullOrEmpty(traceInfo.RequestPath) && !string.IsNullOrEmpty(log.RequestPath))
            {
                traceInfo.RequestPath = log.RequestPath;
            }

            if (string.IsNullOrEmpty(traceInfo.RequestMethod) && !string.IsNullOrEmpty(log.RequestMethod))
            {
                traceInfo.RequestMethod = log.RequestMethod;
            }

            if (log.Level >= LogLevel.Error)
            {
                traceInfo.HasError = true;
            }
        }
    }

    private class TraceInfo
    {
        public string RequestId { get; set; } = string.Empty;
        public int LogCount { get; set; }
        public DateTime FirstTimestamp { get; set; } = DateTime.MaxValue;
        public DateTime LastTimestamp { get; set; } = DateTime.MinValue;
        public string? RequestPath { get; set; }
        public string? RequestMethod { get; set; }
        public int? ResponseStatusCode { get; set; }
        public bool HasError { get; set; }
    }
}
