using Azrng.DevLogDashboard.Background;
using Azrng.DevLogDashboard.Extensions;
using Azrng.DevLogDashboard.Middleware;
using Azrng.DevLogDashboard.Models;
using Azrng.DevLogDashboard.Options;
using Azrng.DevLogDashboard.Storage;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace DevLogDashboard.Test.Middleware;

/// <summary>
/// DevLogDashboardLogger tests.
/// </summary>
public class DevLogDashboardLoggerTest
{
    [Fact]
    public async Task Log_WriterDiagnosticsShouldNotReenterDashboardQueue()
    {
        var store = new Mock<ILogStore>();
        using var services = new ServiceCollection()
            .AddLogging()
            .AddDevLogDashboard(_ => store.Object)
            .BuildServiceProvider();
        var queue = services.GetRequiredService<IBackgroundLogQueue>();
        var writer = services.GetServices<IHostedService>().OfType<BackgroundLogWriter>().Single();
        var logger = services.GetRequiredService<ILogger<DevLogDashboardLoggerTest>>();
        var persisted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var messages = new List<string>();
        store.Setup(x => x.AddBatchAsync(It.IsAny<IEnumerable<LogEntry>>(), It.IsAny<CancellationToken>()))
            .Callback<IEnumerable<LogEntry>, CancellationToken>((batch, _) =>
            {
                messages.AddRange(batch.Select(x => x.Message));
                if (messages.Count == 1)
                {
                    logger.LogInformation("存储内部诊断");
                }

                persisted.TrySetResult();
            });

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await writer.StartAsync(timeout.Token);
        logger.LogInformation("业务日志");
        await persisted.Task.WaitAsync(timeout.Token);
        await writer.StopAsync(timeout.Token);

        messages.Should().Equal("业务日志");
        queue.GetQueuedCount().Should().Be(0);
    }

    [Fact]
    public void Log_WithActiveScope_ShouldPersistScopeValues()
    {
        // Arrange
        LogEntry? capturedEntry = null;
        var queueMock = new Mock<IBackgroundLogQueue>();
        queueMock.Setup(x => x.QueueLogEntryAsync(It.IsAny<LogEntry>()))
            .Callback<LogEntry>(entry => capturedEntry = entry)
            .Returns(ValueTask.CompletedTask);

        var logger = new DevLogDashboardLogger(
            "DevLogDashboard.Test",
            new DevLogDashboardOptions(),
            new HttpContextAccessor(),
            queueMock.Object,
            "Development");

        logger.SetScopeProvider(new LoggerExternalScopeProvider());

        // Act
        using (((ILogger)logger).BeginScope("scope-a"))
        using (((ILogger)logger).BeginScope("scope-b"))
        {
            logger.Log(
                LogLevel.Information,
                new EventId(1, "test"),
                "message",
                null,
                static (state, _) => state);
        }

        // Assert
        capturedEntry.Should().NotBeNull();
        capturedEntry!.Properties.Should().ContainKey("_scopes");
        var scopes = capturedEntry.Properties["_scopes"].Should().BeAssignableTo<List<string>>().Subject;
        scopes.Should().ContainInOrder("scope-a", "scope-b");
    }
}
