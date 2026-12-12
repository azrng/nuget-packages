using Azrng.Core;
using Azrng.Core.Enums;
using Azrng.Core.Helpers;
using FluentAssertions;
using Xunit;

namespace Azrng.Core.Test.Helpers;

[Collection("核心日志配置")]
public class LocalLogHelperTests : IDisposable
{
    private readonly string _logPath;
    private readonly LogLevel _originalLevel;

    public LocalLogHelperTests()
    {
        _originalLevel = CoreGlobalConfig.MinimumLevel;
        _logPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs");
    }

    public void Dispose()
    {
        CoreGlobalConfig.MinimumLevel = _originalLevel;
    }

    private string? GetLatestLogFilePath()
    {
        if (!Directory.Exists(_logPath)) return null;
        return new DirectoryInfo(_logPath)
            .GetFiles("*.log")
            .Where(f => f.Name != "error.log")
            .OrderByDescending(f => f.LastWriteTime)
            .FirstOrDefault()?.FullName;
    }

    private string? GetLatestLogContent()
    {
        var path = GetLatestLogFilePath();
        if (path == null || !File.Exists(path)) return null;
        return File.ReadAllText(path);
    }

    #region WriteMyLogs

    [Fact]
    public async Task WriteMyLogs_ValidArgs_EnqueuesAndFlushesToFile()
    {
        var msg = $"WriteMyLogs_Test_{Guid.NewGuid():N}";
        LocalLogHelper.WriteMyLogs("Info", msg);
        await LocalLogHelper.FlushAsync();

        var content = GetLatestLogContent();
        content.Should().Contain(msg);
        content.Should().Contain("Info");
    }

    #endregion

    #region WriteMyLogsAsync

    [Fact]
    public async Task WriteMyLogsAsync_ValidArgs_EnqueuesAndFlushesToFile()
    {
        var msg = $"WriteMyLogsAsync_Test_{Guid.NewGuid():N}";
        await LocalLogHelper.WriteMyLogsAsync("Debug", msg);
        await LocalLogHelper.FlushAsync();

        var content = GetLatestLogContent();
        content.Should().Contain(msg);
        content.Should().Contain("Debug");
    }

    #endregion

    #region FlushAsync

    [Fact]
    public async Task FlushAsync_EmptyQueue_DoesNotThrow()
    {
        var act = () => LocalLogHelper.FlushAsync();
        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task FlushAsync_WithPendingLogs_WritesToFile()
    {
        var msg = $"FlushAsync_Test_{Guid.NewGuid():N}";
        await LocalLogHelper.WriteMyLogsAsync("Info", msg);
        await LocalLogHelper.FlushAsync();

        var content = GetLatestLogContent();
        content.Should().Contain(msg);
    }

    #endregion

    #region LogXxx - level filter (sync)

    [Fact]
    public async Task LogTrace_WhenMinimumLevelIsTrace_WritesLog()
    {
        CoreGlobalConfig.MinimumLevel = LogLevel.Trace;
        var msg = $"LogTrace_Test_{Guid.NewGuid():N}";

        LocalLogHelper.LogTrace(msg);

        await LocalLogHelper.FlushAsync();
        var content = GetLatestLogContent();
        content.Should().Contain(msg);
        content.Should().Contain("Trace");
    }

    [Fact]
    public async Task LogTrace_WhenMinimumLevelIsInformation_DoesNotWriteLog()
    {
        CoreGlobalConfig.MinimumLevel = LogLevel.Information;
        var msg = $"LogTrace_Filtered_{Guid.NewGuid():N}";

        LocalLogHelper.LogTrace(msg);

        await LocalLogHelper.FlushAsync();
        var content = GetLatestLogContent();
        content.Should().NotContain(msg);
    }

    [Fact]
    public async Task LogDebug_WhenMinimumLevelIsDebug_WritesLog()
    {
        CoreGlobalConfig.MinimumLevel = LogLevel.Debug;
        var msg = $"LogDebug_Test_{Guid.NewGuid():N}";

        LocalLogHelper.LogDebug(msg);

        await LocalLogHelper.FlushAsync();
        var content = GetLatestLogContent();
        content.Should().Contain(msg);
        content.Should().Contain("Debug");
    }

    [Fact]
    public async Task LogDebug_WhenMinimumLevelIsWarning_DoesNotWriteLog()
    {
        CoreGlobalConfig.MinimumLevel = LogLevel.Warning;
        var msg = $"LogDebug_Filtered_{Guid.NewGuid():N}";

        LocalLogHelper.LogDebug(msg);

        await LocalLogHelper.FlushAsync();
        var content = GetLatestLogContent();
        content.Should().NotContain(msg);
    }

    [Fact]
    public async Task LogInformation_WhenMinimumLevelIsInformation_WritesLog()
    {
        CoreGlobalConfig.MinimumLevel = LogLevel.Information;
        var msg = $"LogInformation_Test_{Guid.NewGuid():N}";

        LocalLogHelper.LogInformation(msg);

        await LocalLogHelper.FlushAsync();
        var content = GetLatestLogContent();
        content.Should().Contain(msg);
        content.Should().Contain("Information");
    }

    [Fact]
    public async Task LogInformation_WhenMinimumLevelIsError_DoesNotWriteLog()
    {
        CoreGlobalConfig.MinimumLevel = LogLevel.Error;
        var msg = $"LogInformation_Filtered_{Guid.NewGuid():N}";

        LocalLogHelper.LogInformation(msg);

        await LocalLogHelper.FlushAsync();
        var content = GetLatestLogContent();
        content.Should().NotContain(msg);
    }

    [Fact]
    public async Task LogWarning_WhenMinimumLevelIsWarning_WritesLog()
    {
        CoreGlobalConfig.MinimumLevel = LogLevel.Warning;
        var msg = $"LogWarning_Test_{Guid.NewGuid():N}";

        LocalLogHelper.LogWarning(msg);

        await LocalLogHelper.FlushAsync();
        var content = GetLatestLogContent();
        content.Should().Contain(msg);
        content.Should().Contain("Warning");
    }

    [Fact]
    public async Task LogWarning_WhenMinimumLevelIsCritical_DoesNotWriteLog()
    {
        CoreGlobalConfig.MinimumLevel = LogLevel.Critical;
        var msg = $"LogWarning_Filtered_{Guid.NewGuid():N}";

        LocalLogHelper.LogWarning(msg);

        await LocalLogHelper.FlushAsync();
        var content = GetLatestLogContent();
        content.Should().NotContain(msg);
    }

    [Fact]
    public async Task LogError_WhenMinimumLevelIsError_WritesLog()
    {
        CoreGlobalConfig.MinimumLevel = LogLevel.Error;
        var msg = $"LogError_Test_{Guid.NewGuid():N}";

        LocalLogHelper.LogError(msg);

        await LocalLogHelper.FlushAsync();
        var content = GetLatestLogContent();
        content.Should().Contain(msg);
        content.Should().Contain("Error");
    }

    [Fact]
    public async Task LogError_WhenMinimumLevelIsNone_DoesNotWriteLog()
    {
        CoreGlobalConfig.MinimumLevel = LogLevel.None;
        var msg = $"LogError_Filtered_{Guid.NewGuid():N}";

        LocalLogHelper.LogError(msg);

        await LocalLogHelper.FlushAsync();
        var content = GetLatestLogContent();
        content.Should().NotContain(msg);
    }

    [Fact]
    public async Task LogCritical_WhenMinimumLevelIsCritical_WritesLog()
    {
        CoreGlobalConfig.MinimumLevel = LogLevel.Critical;
        var msg = $"LogCritical_Test_{Guid.NewGuid():N}";

        LocalLogHelper.LogCritical(msg);

        await LocalLogHelper.FlushAsync();
        var content = GetLatestLogContent();
        content.Should().Contain(msg);
        content.Should().Contain("Critical");
    }

    #endregion

    #region LogXxxAsync - level filter

    [Fact]
    public async Task LogTraceAsync_WhenMinimumLevelIsTrace_WritesLog()
    {
        CoreGlobalConfig.MinimumLevel = LogLevel.Trace;
        var msg = $"LogTraceAsync_Test_{Guid.NewGuid():N}";

        await LocalLogHelper.LogTraceAsync(msg);
        await LocalLogHelper.FlushAsync();

        var content = GetLatestLogContent();
        content.Should().Contain(msg);
        content.Should().Contain("Trace");
    }

    [Fact]
    public async Task LogTraceAsync_WhenMinimumLevelIsInformation_DoesNotWriteLog()
    {
        CoreGlobalConfig.MinimumLevel = LogLevel.Information;
        var msg = $"LogTraceAsync_Filtered_{Guid.NewGuid():N}";

        await LocalLogHelper.LogTraceAsync(msg);
        await LocalLogHelper.FlushAsync();

        var content = GetLatestLogContent();
        content.Should().NotContain(msg);
    }

    [Fact]
    public async Task LogDebugAsync_WhenMinimumLevelIsDebug_WritesLog()
    {
        CoreGlobalConfig.MinimumLevel = LogLevel.Debug;
        var msg = $"LogDebugAsync_Test_{Guid.NewGuid():N}";

        await LocalLogHelper.LogDebugAsync(msg);
        await LocalLogHelper.FlushAsync();

        var content = GetLatestLogContent();
        content.Should().Contain(msg);
        content.Should().Contain("Debug");
    }

    [Fact]
    public async Task LogDebugAsync_WhenMinimumLevelIsWarning_DoesNotWriteLog()
    {
        CoreGlobalConfig.MinimumLevel = LogLevel.Warning;
        var msg = $"LogDebugAsync_Filtered_{Guid.NewGuid():N}";

        await LocalLogHelper.LogDebugAsync(msg);
        await LocalLogHelper.FlushAsync();

        var content = GetLatestLogContent();
        content.Should().NotContain(msg);
    }

    [Fact]
    public async Task LogInformationAsync_WhenMinimumLevelIsInformation_WritesLog()
    {
        CoreGlobalConfig.MinimumLevel = LogLevel.Information;
        var msg = $"LogInformationAsync_Test_{Guid.NewGuid():N}";

        await LocalLogHelper.LogInformationAsync(msg);
        await LocalLogHelper.FlushAsync();

        var content = GetLatestLogContent();
        content.Should().Contain(msg);
        content.Should().Contain("Information");
    }

    [Fact]
    public async Task LogInformationAsync_WhenMinimumLevelIsError_DoesNotWriteLog()
    {
        CoreGlobalConfig.MinimumLevel = LogLevel.Error;
        var msg = $"LogInformationAsync_Filtered_{Guid.NewGuid():N}";

        await LocalLogHelper.LogInformationAsync(msg);
        await LocalLogHelper.FlushAsync();

        var content = GetLatestLogContent();
        content.Should().NotContain(msg);
    }

    [Fact]
    public async Task LogWarningAsync_WhenMinimumLevelIsWarning_WritesLog()
    {
        CoreGlobalConfig.MinimumLevel = LogLevel.Warning;
        var msg = $"LogWarningAsync_Test_{Guid.NewGuid():N}";

        await LocalLogHelper.LogWarningAsync(msg);
        await LocalLogHelper.FlushAsync();

        var content = GetLatestLogContent();
        content.Should().Contain(msg);
        content.Should().Contain("Warning");
    }

    [Fact]
    public async Task LogWarningAsync_WhenMinimumLevelIsCritical_DoesNotWriteLog()
    {
        CoreGlobalConfig.MinimumLevel = LogLevel.Critical;
        var msg = $"LogWarningAsync_Filtered_{Guid.NewGuid():N}";

        await LocalLogHelper.LogWarningAsync(msg);
        await LocalLogHelper.FlushAsync();

        var content = GetLatestLogContent();
        content.Should().NotContain(msg);
    }

    [Fact]
    public async Task LogErrorAsync_WhenMinimumLevelIsError_WritesLog()
    {
        CoreGlobalConfig.MinimumLevel = LogLevel.Error;
        var msg = $"LogErrorAsync_Test_{Guid.NewGuid():N}";

        await LocalLogHelper.LogErrorAsync(msg);
        await LocalLogHelper.FlushAsync();

        var content = GetLatestLogContent();
        content.Should().Contain(msg);
        content.Should().Contain("Error");
    }

    [Fact]
    public async Task LogErrorAsync_WhenMinimumLevelIsNone_DoesNotWriteLog()
    {
        CoreGlobalConfig.MinimumLevel = LogLevel.None;
        var msg = $"LogErrorAsync_Filtered_{Guid.NewGuid():N}";

        await LocalLogHelper.LogErrorAsync(msg);
        await LocalLogHelper.FlushAsync();

        var content = GetLatestLogContent();
        content.Should().NotContain(msg);
    }

    [Fact]
    public async Task LogCriticalAsync_WhenMinimumLevelIsCritical_WritesLog()
    {
        CoreGlobalConfig.MinimumLevel = LogLevel.Critical;
        var msg = $"LogCriticalAsync_Test_{Guid.NewGuid():N}";

        await LocalLogHelper.LogCriticalAsync(msg);
        await LocalLogHelper.FlushAsync();

        var content = GetLatestLogContent();
        content.Should().Contain(msg);
        content.Should().Contain("Critical");
    }

    #endregion

    #region Log format

    [Fact]
    public async Task WriteMyLogsAsync_WritesCorrectFormat()
    {
        var msg = $"Format_Test_{Guid.NewGuid():N}";
        await LocalLogHelper.WriteMyLogsAsync("Info", msg);
        await LocalLogHelper.FlushAsync();

        var content = GetLatestLogContent();
        content.Should().Contain("==> Info\t");
    }

    [Fact]
    public async Task FlushAsync_CreatesLogDirectory()
    {
        await LocalLogHelper.WriteMyLogsAsync("Info", "dir_check");
        await LocalLogHelper.FlushAsync();

        Directory.Exists(_logPath).Should().BeTrue();
    }

    [Fact]
    public async Task FlushAsync_CreatesLogFileWithDateName()
    {
        var msg = $"DateName_Test_{Guid.NewGuid():N}";
        await LocalLogHelper.WriteMyLogsAsync("Info", msg);
        await LocalLogHelper.FlushAsync();

        var logFile = GetLatestLogFilePath();
        logFile.Should().NotBeNull();
        Path.GetFileNameWithoutExtension(logFile).Should().Be(DateTime.Now.ToString("yyyyMMdd"));
    }

    #endregion

    [Fact]
    public async Task FlushAsync_ShouldRecoverMessagesAfterFileContention()
    {
        Directory.CreateDirectory(_logPath);
        var path = Path.Combine(_logPath, DateTime.Now.ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture) + ".log");
        var first = Guid.NewGuid().ToString("N");
        var second = Guid.NewGuid().ToString("N");
        using (File.Open(path, FileMode.OpenOrCreate, FileAccess.Write, FileShare.None))
        {
            LocalLogHelper.LogError(first);
            LocalLogHelper.LogError(second);
            await Assert.ThrowsAnyAsync<IOException>(LocalLogHelper.FlushAsync);
        }

        await LocalLogHelper.FlushAsync();
        var content = await File.ReadAllTextAsync(path);
        var lines = content.Split(Environment.NewLine);
        Assert.Single(lines, line => line.Contains(first));
        Assert.Single(lines, line => line.Contains(second));
        Assert.True(content.IndexOf(second, StringComparison.Ordinal) > content.IndexOf(first, StringComparison.Ordinal));
    }

    #region 队列溢出行为

    [Fact]
    public async Task WriteMyLogs_BurstBeyondWakeThreshold_FlushesAllWithoutThrowing()
    {
        // 超过唤醒阈值（1000）但未达硬上限（10000）：全部入队的日志必须能在 FlushAsync 后落盘
        var first = $"Burst_First_{Guid.NewGuid():N}";
        var last = $"Burst_Last_{Guid.NewGuid():N}";

        Func<Task> act = async () =>
        {
            LocalLogHelper.WriteMyLogs("Info", first);
            for (var i = 0; i < 1200; i++)
                LocalLogHelper.WriteMyLogs("Info", $"Burst_{i}");
            LocalLogHelper.WriteMyLogs("Info", last);
            await LocalLogHelper.FlushAsync();
        };

        await act.Should().NotThrowAsync();
        var content = GetLatestLogContent();
        content.Should().Contain(last);
        content.Should().Contain(first);
    }

    [Fact]
    public async Task ConcurrentProducers_ShouldRespectCapacityAndReportLostMessagesOnce()
    {
        // 独立写入器不启动后台消费，保证所有生产者都在同一轮容量限制内。
        var directory = NewDirectory();
        var writer = new LocalLogWriter(directory);
        var day = new DateTime(2026, 1, 1);
        Parallel.For(0, 10500, i => writer.Enqueue(day, "Info", $"entry-{i}"));
        var path = Path.Combine(directory, "20260101.log");
        using (File.Open(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            await Assert.ThrowsAnyAsync<IOException>(writer.FlushAsync);

        await Task.WhenAll(writer.FlushAsync(), writer.FlushAsync());
        var lines = await File.ReadAllLinesAsync(path);
        Assert.Equal(10001, lines.Length);
        Assert.Equal(10000, lines.Where(line => line.Contains("entry-")).Distinct().Count());
        Assert.Single(lines, line => line.Contains("丢弃 500 条日志"));
    }

    [Fact]
    public async Task BackgroundWriter_ShouldWakeAndDrainAcrossBatches()
    {
        var directory = NewDirectory();
        var writer = new LocalLogWriter(directory);
        var date = new DateTime(2026, 1, 1);
        for (var i = 0; i < 1201; i++)
            writer.Enqueue(date, "Info", $"entry-{i}");

        using var stop = new CancellationTokenSource();
        var worker = writer.RunAsync(stop.Token);
        var path = Path.Combine(directory, "20260101.log");
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            while (!File.Exists(path) || ReadLines().Length < 1201)
                await Task.Delay(20, timeout.Token);
        }
        finally
        {
            stop.Cancel();
            await worker.WaitAsync(TimeSpan.FromSeconds(3));
        }

        Assert.Equal(1201, File.ReadLines(path).Count());

        string[] ReadLines()
        {
            using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        }
    }

    [Fact]
    public async Task FlushAsync_ShouldKeepOnlyUncommittedBatchesOnFailure()
    {
        var directory = NewDirectory();
        var writer = new LocalLogWriter(directory);
        var day = new DateTime(2026, 1, 1);
        var tomorrow = Path.Combine(directory, "20260102.log");
        for (var i = 0; i < 501; i++)
            writer.Enqueue(day, "Info", $"entry-{i}");
        writer.Enqueue(day.AddDays(1), "Info", "next-day");

        using (File.Open(tomorrow, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            await Assert.ThrowsAnyAsync<IOException>(writer.FlushAsync);
        await writer.FlushAsync();

        Assert.Equal(501, File.ReadLines(Path.Combine(directory, "20260101.log")).Count());
        Assert.EndsWith("next-day", Assert.Single(File.ReadLines(tomorrow)));
    }

    [Fact]
    public async Task FlushAsync_ShouldUseGregorianDatesRegardlessOfCulture()
    {
        var previous = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("th-TH");
            var directory = NewDirectory();
            var writer = new LocalLogWriter(directory);
            writer.Enqueue(new DateTime(2026, 1, 2, 8, 30, 0), "Info", "message");
            await writer.FlushAsync();
            Assert.StartsWith("2026-01-02 08:30:00", File.ReadAllText(Path.Combine(directory, "20260102.log")));
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public async Task CleanupAsync_ShouldOnlyRemoveExpiredDailyLogs()
    {
        var directory = NewDirectory();
        var writer = new LocalLogWriter(directory);
        var now = new DateTime(2026, 2, 1, 12, 0, 0);
        foreach (var file in new[] { "20260101.log", "20260131.log", "20260102.log", "20260230.log", "audit.log", "error.log" })
        {
            var path = Path.Combine(directory, file);
            File.WriteAllText(path, "test");
            File.SetLastWriteTime(path, now.AddDays(file == "20260131.log" ? -1 : -10));
        }

        using (File.Open(Path.Combine(directory, "20260102.log"), FileMode.Open, FileAccess.Write, FileShare.None))
            await writer.CleanupAsync(now, 7);

        Assert.False(File.Exists(Path.Combine(directory, "20260101.log")));
        foreach (var file in new[] { "20260131.log", "20260102.log", "20260230.log", "audit.log", "error.log" })
            Assert.True(File.Exists(Path.Combine(directory, file)), file);
    }

    [Theory]
    [InlineData(0, 7)]
    [InlineData(-1, 7)]
    [InlineData(1, 1)]
    [InlineData(30, 30)]
    public void CleanupInterval_ShouldControlNextRun(int interval, int expectedDays)
    {
        var now = new DateTime(2026, 2, 1, 12, 0, 0);
        Assert.Equal(now.Date.AddDays(expectedDays).AddHours(2), LocalLogHelper.NextCleanup(now, interval));
    }

    private static string NewDirectory() =>
        Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "log-tests", Guid.NewGuid().ToString("N"))).FullName;

    #endregion
}
