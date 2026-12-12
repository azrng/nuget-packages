using Azrng.DevLogDashboard.Background;
using Azrng.DevLogDashboard.Models;
using Azrng.DevLogDashboard.Storage;
using DevLogDashboard.Test.Helpers;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace DevLogDashboard.Test.Background;

/// <summary>
/// BackgroundLogWriter 单元测试
/// </summary>
public class BackgroundLogWriterTest
{
    private readonly TestDataGenerator _generator;

    public BackgroundLogWriterTest()
    {
        _generator = new TestDataGenerator();
    }

    private static async Task RunWriterForAsync(BackgroundLogWriter writer, TimeSpan runDuration, CancellationToken stopToken = default)
    {
        await writer.StartAsync(CancellationToken.None);

        try
        {
            await Task.Delay(runDuration, stopToken);
        }
        catch (OperationCanceledException) when (stopToken.IsCancellationRequested)
        {
            // 测试主动结束时允许中断等待
        }
        finally
        {
            await writer.StopAsync(CancellationToken.None);
        }
    }

    // ========== 构造函数测试 ==========

    [Fact]
    public void Constructor_WhenQueueIsNull_ShouldThrowArgumentNullException()
    {
        // Arrange
        var storeMock = new Mock<ILogStore>();
        var loggerMock = new Mock<ILogger<BackgroundLogWriter>>();
        var options = new BackgroundLogWriterOptions();

        // Act & Assert
        Assert.Throws<ArgumentNullException>(() =>
        {
            new BackgroundLogWriter(null!, storeMock.Object, loggerMock.Object, options);
        });
    }

    [Fact]
    public void Constructor_WhenStoreIsNull_ShouldThrowArgumentNullException()
    {
        // Arrange
        var queueMock = new Mock<IBackgroundLogQueue>();
        var loggerMock = new Mock<ILogger<BackgroundLogWriter>>();
        var options = new BackgroundLogWriterOptions();

        // Act & Assert
        Assert.Throws<ArgumentNullException>(() =>
        {
            new BackgroundLogWriter(queueMock.Object, null!, loggerMock.Object, options);
        });
    }

    [Fact]
    public void Constructor_WhenLoggerIsNull_ShouldThrowArgumentNullException()
    {
        // Arrange
        var queueMock = new Mock<IBackgroundLogQueue>();
        var storeMock = new Mock<ILogStore>();
        var options = new BackgroundLogWriterOptions();

        // Act & Assert
        Assert.Throws<ArgumentNullException>(() =>
        {
            new BackgroundLogWriter(queueMock.Object, storeMock.Object, null!, options);
        });
    }

    [Fact]
    public void Constructor_WhenOptionsIsNull_ShouldThrowArgumentNullException()
    {
        // Arrange
        var queueMock = new Mock<IBackgroundLogQueue>();
        var storeMock = new Mock<ILogStore>();
        var loggerMock = new Mock<ILogger<BackgroundLogWriter>>();

        // Act & Assert
        Assert.Throws<ArgumentNullException>(() =>
        {
            new BackgroundLogWriter(queueMock.Object, storeMock.Object, loggerMock.Object, null!);
        });
    }

    // ========== 基础执行测试 ==========

    [Fact]
    public async Task ExecuteAsync_ShouldProcessBatches()
    {
        // Arrange
        var queueMock = new Mock<IBackgroundLogQueue>();
        var storeMock = new Mock<ILogStore>();
        var loggerMock = new Mock<ILogger<BackgroundLogWriter>>();

        var logs = _generator.CreateLogEntries(5);

        var batches = new Queue<List<LogEntry>>([logs]);
        queueMock.Setup(x => x.DequeueBatchAsync(10, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => batches.TryDequeue(out var batch) ? batch : []);
        queueMock.Setup(x => x.GetQueuedCount()).Returns(0);

        var options = new BackgroundLogWriterOptions
        {
            BatchSize = 10,
            PollInterval = TimeSpan.FromMilliseconds(100)
        };

        var writer = new BackgroundLogWriter(
            queueMock.Object,
            storeMock.Object,
            loggerMock.Object,
            options
        );

        // Act
        await RunWriterForAsync(writer, TimeSpan.FromMilliseconds(150));

        // Assert
        storeMock.Verify(x => x.AddBatchAsync(
            It.Is<IEnumerable<LogEntry>>(items => items.Count() == 5),
            It.IsAny<CancellationToken>()
        ), Times.AtLeastOnce());
    }

    [Fact]
    public async Task ExecuteAsync_WhenQueueHasMore_ShouldContinueProcessing()
    {
        // Arrange
        var queueMock = new Mock<IBackgroundLogQueue>();
        var storeMock = new Mock<ILogStore>();
        var loggerMock = new Mock<ILogger<BackgroundLogWriter>>();

        var logs1 = _generator.CreateLogEntries(10);
        var logs2 = _generator.CreateLogEntries(10);

        var batches = new Queue<List<LogEntry>>([logs1, logs2]);
        queueMock.Setup(x => x.DequeueBatchAsync(10, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => batches.TryDequeue(out var batch) ? batch : []);

        var options = new BackgroundLogWriterOptions
        {
            BatchSize = 10,
            PollInterval = TimeSpan.FromMilliseconds(50)
        };

        var writer = new BackgroundLogWriter(
            queueMock.Object,
            storeMock.Object,
            loggerMock.Object,
            options
        );

        // Act
        await RunWriterForAsync(writer, TimeSpan.FromMilliseconds(300));

        // Assert - 应该至少处理两次
        storeMock.Verify(x => x.AddBatchAsync(
            It.IsAny<IEnumerable<LogEntry>>(),
            It.IsAny<CancellationToken>()
        ), Times.AtLeast(2));
    }

    // ========== 异常处理测试 ==========

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ExecuteAsync_WhenStoreOrQueueThrows_ShouldLogAndContinue(bool failStore)
    {
        var queue = new Mock<IBackgroundLogQueue>();
        var store = new Mock<ILogStore>();
        var logger = new Mock<ILogger<BackgroundLogWriter>>();
        var persisted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var error = new InvalidOperationException("首次读取或写入失败");
        var logs = _generator.CreateLogEntries(1);

        // 只触发一次异常，验证后台任务恢复后仍可写入。
        var reads = queue.SetupSequence(x => x.DequeueBatchAsync(10, It.IsAny<CancellationToken>()));
        var writes = store.SetupSequence(x => x.AddBatchAsync(It.IsAny<IEnumerable<LogEntry>>(), It.IsAny<CancellationToken>()));
        if (failStore)
        {
            writes.ThrowsAsync(error);
        }
        else
        {
            reads.ThrowsAsync(error);
        }

        reads.ReturnsAsync(logs).ReturnsAsync(new List<LogEntry>());
        writes.Returns(() =>
        {
            persisted.TrySetResult();
            return ValueTask.CompletedTask;
        });

        using var writer = new BackgroundLogWriter(queue.Object, store.Object, logger.Object,
            new BackgroundLogWriterOptions { BatchSize = 10, PollInterval = TimeSpan.FromMilliseconds(20) });
        await writer.StartAsync(CancellationToken.None);
        await persisted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await writer.StopAsync(CancellationToken.None);

        logger.Verify(x => x.Log(
            LogLevel.Error, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(), error,
            It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
    }

    // ========== 关闭和刷新测试 ==========

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task ExecuteAsync_ShouldRetrySameBatchBeforeNextAndLimitFailures(int failures)
    {
        var queue = new BackgroundLogQueue();
        await queue.QueueLogEntryAsync(new LogEntry { Id = "a" });
        await queue.QueueLogEntryAsync(new LogEntry { Id = "b" });
        var store = new Mock<ILogStore>();
        var logger = new Mock<ILogger<BackgroundLogWriter>>();
        var attempts = new List<string>();
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        store.Setup(x => x.AddBatchAsync(It.IsAny<IEnumerable<LogEntry>>(), It.IsAny<CancellationToken>()))
            .Returns<IEnumerable<LogEntry>, CancellationToken>((batch, _) =>
            {
                var id = batch.Single().Id;
                attempts.Add(id);
                if (id == "b")
                {
                    finished.TrySetResult();
                }
                else if (attempts.Count <= failures)
                {
                    throw new IOException("模拟写入失败");
                }

                return ValueTask.CompletedTask;
            });

        using var writer = new BackgroundLogWriter(queue, store.Object, logger.Object,
            new BackgroundLogWriterOptions { BatchSize = 1, PollInterval = TimeSpan.FromMilliseconds(5) });
        await writer.StartAsync(CancellationToken.None);
        await finished.Task.WaitAsync(TimeSpan.FromSeconds(3));
        await writer.StopAsync(CancellationToken.None);

        attempts.Should().Equal(Enumerable.Repeat("a", Math.Min(failures + 1, 3)).Append("b"));
        logger.Verify(x => x.Log(LogLevel.Error, It.IsAny<EventId>(),
            It.Is<It.IsAnyType>((state, _) => (state.ToString() ?? string.Empty).Contains("未确认写入 1 条")),
            It.IsAny<Exception>(), It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            failures == 3 ? Times.Once() : Times.Never());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task StopAsync_ShouldRetryInterruptedBatchBeforeQueuedEntries(bool stopDuringWrite)
    {
        var queue = new BackgroundLogQueue();
        await queue.QueueLogEntryAsync(new LogEntry { Id = "a" });
        await queue.QueueLogEntryAsync(new LogEntry { Id = "b" });
        var store = new Mock<ILogStore>();
        var attempts = new List<string>();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        store.Setup(x => x.AddBatchAsync(It.IsAny<IEnumerable<LogEntry>>(), It.IsAny<CancellationToken>()))
            .Returns<IEnumerable<LogEntry>, CancellationToken>((batch, token) =>
            {
                attempts.Add(batch.Single().Id);
                if (started.TrySetResult())
                {
                    if (stopDuringWrite)
                    {
                        return new ValueTask(Task.Delay(Timeout.InfiniteTimeSpan, token));
                    }

                    throw new IOException("等待重试时停机");
                }

                token.ThrowIfCancellationRequested();
                return ValueTask.CompletedTask;
            });

        using var writer = new BackgroundLogWriter(queue, store.Object, Mock.Of<ILogger<BackgroundLogWriter>>(),
            new BackgroundLogWriterOptions { BatchSize = 1, PollInterval = TimeSpan.FromMinutes(1) });
        await writer.StartAsync(CancellationToken.None);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(3));
        await writer.StopAsync(CancellationToken.None);

        attempts.Should().Equal("a", "a", "b");
        queue.GetQueuedCount().Should().Be(0);
    }

    [Fact]
    public async Task ExecuteAsync_PartialWriteShouldReplayOriginalIdsForDeduplication()
    {
        var queue = new BackgroundLogQueue();
        await queue.QueueLogEntryAsync(new LogEntry { Id = "first" });
        await queue.QueueLogEntryAsync(new LogEntry { Id = "second" });
        var store = new Mock<ILogStore>();
        var savedIds = new HashSet<string>();
        var attempts = new List<string[]>();
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        store.Setup(x => x.AddBatchAsync(It.IsAny<IEnumerable<LogEntry>>(), It.IsAny<CancellationToken>()))
            .Returns<IEnumerable<LogEntry>, CancellationToken>((batch, _) =>
            {
                var ids = batch.Select(entry => entry.Id).ToArray();
                attempts.Add(ids);
                foreach (var id in ids)
                {
                    // 模拟存储按主键去重，首次提交第一条后连接中断。
                    savedIds.Add(id);
                    if (attempts.Count == 1)
                    {
                        throw new IOException("部分写入后连接中断");
                    }
                }

                completed.TrySetResult();
                return ValueTask.CompletedTask;
            });

        using var writer = new BackgroundLogWriter(queue, store.Object, Mock.Of<ILogger<BackgroundLogWriter>>(),
            new BackgroundLogWriterOptions { PollInterval = TimeSpan.FromMilliseconds(5) });
        await writer.StartAsync(CancellationToken.None);
        await completed.Task.WaitAsync(TimeSpan.FromSeconds(3));
        await writer.StopAsync(CancellationToken.None);

        attempts.Should().HaveCount(2);
        attempts[1].Should().Equal(attempts[0]);
        savedIds.Should().BeEquivalentTo("first", "second");
    }

    [Fact]
    public async Task StopAsync_ShouldRespectFlushTimeoutWithOnlyAnUnconfirmedBatch()
    {
        var queue = new BackgroundLogQueue();
        await queue.QueueLogEntryAsync(new LogEntry { Id = "pending" });
        var store = new Mock<ILogStore>();
        var logger = new Mock<ILogger<BackgroundLogWriter>>();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var attempts = 0;
        store.Setup(x => x.AddBatchAsync(It.IsAny<IEnumerable<LogEntry>>(), It.IsAny<CancellationToken>()))
            .Returns<IEnumerable<LogEntry>, CancellationToken>((_, token) =>
            {
                attempts++;
                started.TrySetResult();
                return new ValueTask(Task.Delay(Timeout.InfiniteTimeSpan, token));
            });

        using var writer = new BackgroundLogWriter(queue, store.Object, logger.Object,
            new BackgroundLogWriterOptions { ShutdownFlushTimeout = TimeSpan.FromMilliseconds(100) });
        await writer.StartAsync(CancellationToken.None);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(3));
        await writer.StopAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(3));

        attempts.Should().Be(2);
        logger.Verify(x => x.Log(LogLevel.Error, It.IsAny<EventId>(),
            It.Is<It.IsAnyType>((state, _) => (state.ToString() ?? string.Empty).Contains("日志刷新超时")),
            null, It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
    }

    [Fact]
    public async Task ExecuteAsync_WhenCancelled_ShouldFlushRemainingLogs()
    {
        var queue = new BackgroundLogQueue();
        var store = new Mock<ILogStore>();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var logs = _generator.CreateLogEntries(3);
        foreach (var log in logs)
        {
            await queue.QueueLogEntryAsync(log);
        }

        // 让首次初始化等待停机信号，确保三条日志均由关闭阶段写入。
        store.Setup(x => x.InitializeAsync(It.IsAny<CancellationToken>()))
            .Returns<CancellationToken>(token => started.TrySetResult()
                ? Task.Delay(Timeout.InfiniteTimeSpan, token)
                : Task.CompletedTask);
        using var writer = new BackgroundLogWriter(queue, store.Object, Mock.Of<ILogger<BackgroundLogWriter>>(),
            new BackgroundLogWriterOptions { BatchSize = 2 });

        await writer.StartAsync(CancellationToken.None);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await writer.StopAsync(CancellationToken.None);

        queue.GetQueuedCount().Should().Be(0);
        store.Verify(x => x.AddBatchAsync(It.Is<IEnumerable<LogEntry>>(batch => batch.SequenceEqual(logs.Take(2))),
            It.IsAny<CancellationToken>()), Times.Once);
        store.Verify(x => x.AddBatchAsync(It.Is<IEnumerable<LogEntry>>(batch => batch.SequenceEqual(logs.Skip(2))),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ExecuteAsync_OnShutdown_ShouldLogShutdownMessage()
    {
        // Arrange
        var queueMock = new Mock<IBackgroundLogQueue>();
        var storeMock = new Mock<ILogStore>();
        var loggerMock = new Mock<ILogger<BackgroundLogWriter>>();

        queueMock.Setup(x => x.DequeueBatchAsync(10, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<LogEntry>());
        queueMock.Setup(x => x.GetQueuedCount()).Returns(0);

        var options = new BackgroundLogWriterOptions
        {
            BatchSize = 10,
            PollInterval = TimeSpan.FromMilliseconds(100)
        };

        var writer = new BackgroundLogWriter(
            queueMock.Object,
            storeMock.Object,
            loggerMock.Object,
            options
        );

        // Act
        await RunWriterForAsync(writer, TimeSpan.FromMilliseconds(150));

        // Assert
        loggerMock.Verify(
            x => x.Log(
                LogLevel.Information,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((v, t) => v.ToString()!.Contains("started")),
                null,
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);

        loggerMock.Verify(
            x => x.Log(
                LogLevel.Information,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((v, t) => v.ToString()!.Contains("stopped")),
                null,
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }

    // ========== 批量大小测试 ==========

    [Fact]
    public async Task ExecuteAsync_ShouldRespectBatchSize()
    {
        var queue = new BackgroundLogQueue();
        foreach (var log in _generator.CreateLogEntries(12))
        {
            await queue.QueueLogEntryAsync(log);
        }

        var sizes = new List<int>();
        var store = new Mock<ILogStore>();
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        store.Setup(x => x.AddBatchAsync(It.IsAny<IEnumerable<LogEntry>>(), It.IsAny<CancellationToken>()))
            .Callback<IEnumerable<LogEntry>, CancellationToken>((batch, _) =>
            {
                sizes.Add(batch.Count());
                if (sizes.Count == 3)
                {
                    completed.TrySetResult();
                }
            });

        using var writer = new BackgroundLogWriter(queue, store.Object, Mock.Of<ILogger<BackgroundLogWriter>>(),
            new BackgroundLogWriterOptions { BatchSize = 5, PollInterval = TimeSpan.FromSeconds(30) });
        await writer.StartAsync(CancellationToken.None);
        await completed.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await writer.StopAsync(CancellationToken.None);

        sizes.Should().Equal(5, 5, 2);
    }

    // ========== 轮询间隔测试 ==========

    [Fact]
    public async Task ExecuteAsync_ShouldRespectPollInterval()
    {
        // Arrange
        var queueMock = new Mock<IBackgroundLogQueue>();
        var storeMock = new Mock<ILogStore>();
        var loggerMock = new Mock<ILogger<BackgroundLogWriter>>();

        queueMock.Setup(x => x.DequeueBatchAsync(10, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<LogEntry>());
        queueMock.Setup(x => x.GetQueuedCount()).Returns(0);

        var pollInterval = TimeSpan.FromMilliseconds(200);

        var options = new BackgroundLogWriterOptions
        {
            BatchSize = 10,
            PollInterval = pollInterval
        };

        var writer = new BackgroundLogWriter(
            queueMock.Object,
            storeMock.Object,
            loggerMock.Object,
            options
        );

        var stopwatch = System.Diagnostics.Stopwatch.StartNew();

        // Act
        await RunWriterForAsync(writer, TimeSpan.FromMilliseconds(300));

        stopwatch.Stop();

        // Assert - 应该至少调用 DequeueBatchAsync 两次
        queueMock.Verify(x => x.DequeueBatchAsync(10, It.IsAny<CancellationToken>()), Times.AtLeast(2));
    }

    // ========== 空队列处理测试 ==========

    [Fact]
    public async Task ExecuteAsync_WhenQueueEmpty_ShouldWaitAndRetry()
    {
        // Arrange
        var queueMock = new Mock<IBackgroundLogQueue>();
        var storeMock = new Mock<ILogStore>();
        var loggerMock = new Mock<ILogger<BackgroundLogWriter>>();

        queueMock.Setup(x => x.DequeueBatchAsync(10, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<LogEntry>());
        queueMock.Setup(x => x.GetQueuedCount()).Returns(0);

        var options = new BackgroundLogWriterOptions
        {
            BatchSize = 10,
            PollInterval = TimeSpan.FromMilliseconds(50)
        };

        var writer = new BackgroundLogWriter(
            queueMock.Object,
            storeMock.Object,
            loggerMock.Object,
            options
        );

        // Act
        await RunWriterForAsync(writer, TimeSpan.FromMilliseconds(200));

        // Assert - 应该多次尝试读取（即使队列为空）
        queueMock.Verify(x => x.DequeueBatchAsync(10, It.IsAny<CancellationToken>()), Times.AtLeast(2));
    }

    // ========== 调试日志测试 ==========

    [Fact]
    public async Task ExecuteAsync_ShouldLogDebugInformation()
    {
        // Arrange
        var queueMock = new Mock<IBackgroundLogQueue>();
        var storeMock = new Mock<ILogStore>();
        var loggerMock = new Mock<ILogger<BackgroundLogWriter>>();

        var logs = _generator.CreateLogEntries(5);

        var batches = new Queue<List<LogEntry>>([logs]);
        queueMock.Setup(x => x.DequeueBatchAsync(10, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => batches.TryDequeue(out var batch) ? batch : []);
        queueMock.Setup(x => x.GetQueuedCount()).Returns(0);

        var options = new BackgroundLogWriterOptions
        {
            BatchSize = 10,
            PollInterval = TimeSpan.FromMilliseconds(100)
        };

        var writer = new BackgroundLogWriter(
            queueMock.Object,
            storeMock.Object,
            loggerMock.Object,
            options
        );

        // Act
        await RunWriterForAsync(writer, TimeSpan.FromMilliseconds(200));

        // Assert - 应该记录调试信息
        loggerMock.Verify(
            x => x.Log(
                LogLevel.Debug,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((v, t) => v.ToString()!.Contains("Persisted")),
                null,
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.AtLeastOnce);
    }

    // ========== Options 默认值测试 ==========

    [Fact]
    public void BackgroundLogWriterOptions_ShouldHaveDefaultValues()
    {
        // Arrange & Act
        var options = new BackgroundLogWriterOptions();

        // Assert
        options.BatchSize.Should().Be(100);
        options.PollInterval.Should().Be(TimeSpan.FromSeconds(1));
        options.ShutdownFlushTimeout.Should().Be(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task ExecuteAsync_ShouldInitializeStoreBeforeWriting()
    {
        // Arrange
        var queue = new BackgroundLogQueue(capacity: 10);
        var storeMock = new Mock<ILogStore>();
        var loggerMock = new Mock<ILogger<BackgroundLogWriter>>();

        var logs = _generator.CreateLogEntries(2);
        foreach (var log in logs)
        {
            await queue.QueueLogEntryAsync(log);
        }

        storeMock.Setup(x => x.InitializeAsync(It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        storeMock.Setup(x => x.AddBatchAsync(It.IsAny<IEnumerable<LogEntry>>(), It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask);

        var writer = new BackgroundLogWriter(
            queue,
            storeMock.Object,
            loggerMock.Object,
            new BackgroundLogWriterOptions
            {
                BatchSize = 10,
                PollInterval = TimeSpan.FromMilliseconds(20)
            });

        // Act
        await writer.StartAsync(CancellationToken.None);
        await Task.Delay(100);
        await writer.StopAsync(CancellationToken.None);

        // Assert
        storeMock.Verify(x => x.InitializeAsync(It.IsAny<CancellationToken>()), Times.Once);
        storeMock.Verify(x => x.AddBatchAsync(
            It.Is<IEnumerable<LogEntry>>(items => items.Count() == 2),
            It.IsAny<CancellationToken>()), Times.AtLeastOnce);
    }
}
