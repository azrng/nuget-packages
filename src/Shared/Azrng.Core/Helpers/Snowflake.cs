using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace Azrng.Core.Helpers
{
    /// <summary>
    /// 雪花ID
    /// </summary>
    public static class Snowflake
    {
        /*
         使用一个 64 bit 的 long 型的数字作为全局唯一 id。在分布式系统中的应用十分广泛，且ID 引入了时间戳，基本上保持自增。
        格式：1bit保留 + 41bit时间戳 + 10bit机器 + 12bit序列号
        第一位不使用，主要是为了避免部分场景变成负数；
        41位时间戳，也就是2的41次方，毫秒为单位，足够保存69年。这里一般存储1970年以来的毫秒数，建议各个系统根据需要自定义这个开始日期；
        10位机器码，理论上可以表示1024台机器。默认自动派生：高5位取本机标识（非回环IPv4地址，无则机器名）的稳定哈希，
        低5位取进程Id右移2位（Windows进程Id按4对齐，直接取低5位只有8个有效值）。
        自动派生只能降低撞号概率（同机不同进程进程Id模128相同、不同机器哈希落入同一桶时仍会撞号），
        不能保证唯一；分布式部署应通过 ConfigureWorkerId 显式配置。
        12位序列号，每个毫秒可分配0~4095。指定时间用尽后自动顺延。
         */

        #region 属性

        private const int WorkerIdBits = 10;
        private const int SequenceBits = 12;
        private const int WorkerIdShift = SequenceBits;
        private const int TimestampShift = WorkerIdBits + SequenceBits;
        private const int WorkerIdMask = (1 << WorkerIdBits) - 1;
        private const int SequenceMask = (1 << SequenceBits) - 1;
        private const long MaxTimestamp = (1L << 41) - 1;
        private static readonly object SyncRoot = new object();

        /// <summary>
        /// 雪花时间戳基准，零毫秒保留给无效 ID。
        /// </summary>
        private static DateTime StartTimestamp { get; } = new DateTime(2018, 3, 15, 0, 0, 0, DateTimeKind.Utc);

        /// <summary>
        /// 当前机器Id，范围为0~1023。首次生成Id时未配置则自动生成。
        /// </summary>
        public static int WorkerId
        {
            get
            {
                Init();
                return _workerId!.Value;
            }
        }

        private static int? _workerId;

        private static bool _hasGeneratedId;

        /// <summary>
        /// 当前实时毫秒的下一个可用序号。
        /// </summary>
        private static int _nextSequence;

        // 允许乱序补录历史时间，必须记住指定毫秒已使用的序号，不能只记全局游标。
        private static readonly Dictionary<long, int> NextByTime = new Dictionary<long, int>();
        private const int HistoryThreshold = 1 << (SequenceBits - 1);
        private static int _realtimeHighWatermark;
        private static long _lastRequestedTime;
        private static long _lastAllocatedTime;
        private static long _firstRealtime;

        /// <summary>
        /// 距离开始时间的毫秒数
        /// </summary>
        private static long _msStart;

        private static Stopwatch _watch = Stopwatch.StartNew();

        /// <summary>
        /// 上次时间
        /// </summary>
        private static long _lastTime;

        #endregion

        #region 核心方法

        /// <summary>
        /// 配置机器Id。应在首次生成Id前调用。
        /// </summary>
        /// <param name="workerId">机器Id，范围为0~1023。</param>
        /// <exception cref="ArgumentOutOfRangeException">机器Id超出范围。</exception>
        /// <exception cref="InvalidOperationException">已经使用其他机器Id生成过Id。</exception>
        public static void ConfigureWorkerId(int workerId)
        {
            if (workerId < 0 || workerId > WorkerIdMask)
                throw new ArgumentOutOfRangeException(nameof(workerId), "机器Id必须在0到1023之间。");

            lock (SyncRoot)
            {
                if (_hasGeneratedId && _workerId != workerId)
                {
                    throw new InvalidOperationException(
                        "雪花Id已经生成，不能切换机器Id。请在首次生成Id前完成配置。");
                }

                _workerId = workerId;
            }
        }

        private static void Init()
        {
            lock (SyncRoot)
            {
                // 初始化WorkerId：未显式配置时按机器标识+进程Id派生，避免多机/多进程默认值撞号产生重复雪花Id
                if (!_workerId.HasValue)
                {
                    _workerId = DeriveDefaultWorkerId();
                }

                // 记录此时距离起点的毫秒数以及开机嘀嗒数
                if (_msStart <= 0 || _watch == null)
                {
                    _msStart = (long)(DateTime.UtcNow - StartTimestamp).TotalMilliseconds;
                    _watch = Stopwatch.StartNew();
                }
            }
        }

        /// <summary>
        /// 获取下一个Id
        /// </summary>
        /// <returns></returns>
        public static long NewId()
        {
            Init();

            lock (SyncRoot)
            {
                while (true)
                {
                    var ms = _msStart + _watch.ElapsedMilliseconds;
                    if (ms > MaxTimestamp)
                        throw new InvalidOperationException("雪花 ID 时间戳已耗尽。");

                    if (ms > _lastTime)
                    {
                        // 普通发号按已用序号的上界为历史补录预留空间，避免每毫秒新增字典项。
                        // 超过半区或混用补录的毫秒单独记账，避免一次峰值占满所有历史时间。
                        if (_nextSequence > HistoryThreshold || NextByTime.ContainsKey(_lastTime))
                            NextByTime[_lastTime] = _nextSequence;
                        else
                            _realtimeHighWatermark = Math.Max(_realtimeHighWatermark, _nextSequence);
                        if (_firstRealtime == 0)
                            _firstRealtime = ms;

                        _lastTime = ms;
                        NextByTime.TryGetValue(ms, out _nextSequence);
                    }

                    if (_nextSequence <= SequenceMask)
                    {
                        _hasGeneratedId = true;
                        return CreateId(_lastTime, WorkerId, _nextSequence++);
                    }

                    // 时钟尚未前进或当前毫秒已经被指定时间发号用尽。
                    Thread.Yield();
                }
            }
        }

        /// <summary>
        /// 使用业务时间生成 ID。当前毫秒容量不足时顺延到下一个有空位的毫秒。
        /// </summary>
        /// <param name="time">本地时间转换为 UTC，未标记的时间按 UTC 处理。</param>
        /// <exception cref="ArgumentOutOfRangeException">时间戳不足一毫秒或超出 41 位上限。</exception>
        /// <exception cref="InvalidOperationException">已无可用的时间戳和序号。</exception>
        public static long NewId(DateTime time)
        {
            var ms = (ToUtc(time) - StartTimestamp).Ticks / TimeSpan.TicksPerMillisecond;
            if (ms <= 0 || ms > MaxTimestamp)
                throw new ArgumentOutOfRangeException(nameof(time), "雪花 ID 时间戳必须在 1 到 2^41-1 毫秒之间。");

            Init();
            lock (SyncRoot)
            {
                // 同一业务时间连续批量导入时，跳过已经耗尽的毫秒。
                var requested = ms;
                if (requested == _lastRequestedTime)
                    ms = _lastAllocatedTime;

                for (; ms <= MaxTimestamp; ms++)
                {
                    int sequence;
                    if (ms == _lastTime)
                        sequence = _nextSequence;
                    else if (!NextByTime.TryGetValue(ms, out sequence) && _firstRealtime != 0 &&
                             ms >= _firstRealtime && ms < _lastTime)
                        sequence = _realtimeHighWatermark;

                    if (sequence > SequenceMask)
                        continue;

                    _lastRequestedTime = requested;
                    _lastAllocatedTime = ms;
                    NextByTime[ms] = sequence + 1;
                    if (ms == _lastTime)
                        _nextSequence = sequence + 1;

                    _hasGeneratedId = true;
                    return CreateId(ms, WorkerId, sequence);
                }

                throw new InvalidOperationException("雪花 ID 时间戳已耗尽。");
            }
        }

        /// <summary>
        /// 尝试分析
        /// </summary>
        /// <param name="id"></param>
        /// <param name="time">时间</param>
        /// <param name="workerId">节点</param>
        /// <param name="sequence">序列号</param>
        /// <returns></returns>
        public static bool TryParse(long id, out DateTime time, out int workerId, out int sequence)
        {
            time = default;
            workerId = default;
            sequence = default;

            if (id <= 0)
                return false;

            var milliseconds = id >> TimestampShift;
            if (milliseconds <= 0 || milliseconds > MaxTimestamp)
                return false;

            time = StartTimestamp.AddMilliseconds(milliseconds);
            workerId = (int)((id >> WorkerIdShift) & WorkerIdMask);
            sequence = (int)(id & SequenceMask);

            return true;
        }

        private static DateTime ToUtc(DateTime time)
        {
            return time.Kind switch
            {
                DateTimeKind.Local => time.ToUniversalTime(),
                _ => DateTime.SpecifyKind(time, DateTimeKind.Utc)
            };
        }

        private static long CreateId(long milliseconds, int workerId, int sequence)
        {
            return (milliseconds << TimestampShift)
                   | ((long)(workerId & WorkerIdMask) << WorkerIdShift)
                   | (long)(sequence & SequenceMask);
        }

        /// <summary>
        /// 默认 WorkerId 派生：高5位取机器标识的稳定哈希，低5位取进程Id右移2位。
        /// </summary>
        internal static int DeriveDefaultWorkerId()
        {
            var machinePart = GetMachineIdentityHash() & 0x1F;
            //右移2位：Windows进程Id按4对齐，直接 & 0x1F 只有8个有效值（同机撞号约1/8）；右移后恢复满32槽，降到约1/32
            var processPart = (Process.GetCurrentProcess().Id >> 2) & 0x1F;
            return machinePart << 5 | processPart;
        }

        /// <summary>
        /// 机器标识哈希：优先取非回环 IPv4 地址，DNS 不可用或无 IPv4 时退回机器名。
        /// </summary>
        private static int GetMachineIdentityHash()
        {
            try
            {
                var ipv4 = Dns.GetHostEntry(Dns.GetHostName())
                    .AddressList
                    .Where(a => a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a))
                    .Select(a => a.ToString())
                    .OrderBy(address => address, StringComparer.Ordinal)
                    .FirstOrDefault();
                if (ipv4 != null)
                {
                    return StableHash(ipv4);
                }
            }
            catch (SocketException)
            {
                // DNS 解析不可用时退回机器名哈希
            }

            return StableHash(Environment.MachineName);
        }

        /// <summary>
        /// FNV-1a 稳定哈希：string.GetHashCode 跨进程随机化，不能用于跨进程一致的身份标识。
        /// </summary>
        internal static int StableHash(string value)
        {
            unchecked
            {
                var hash = 2166136261;
                foreach (var c in value)
                {
                    hash ^= c;
                    hash *= 16777619;
                }

                return (int)hash;
            }
        }

        #endregion
    }
}
