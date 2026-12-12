using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Common.Cache.Redis.Test;

public class RedisLoggingTest
{
    [Fact]
    public async Task ReconnectAndSerializationErrors_DoNotLogCredentialsOrData()
    {
        var secret = Guid.NewGuid().ToString("N");
        var options = Options.Create(new RedisCacheOptions
        {
            ConnectionString = $"localhost,password={secret}",
            InitErrorIntervalSecond = 0
        });
        var logs = new List<string>();
        var database = new FakeRedisDatabase();
        await using var manager = new RedisManage(new RecordingLogger<RedisManage>(logs), options,
            new FakeRedisConnectionFactory(
                () => throw new InvalidOperationException(secret),
                () => throw new InvalidOperationException(secret),
                () => new FakeRedisConnection(database, new FakeRedisSubscriber())));
        var provider = new RedisProvider(options, manager, new RecordingLogger<RedisProvider>(logs));

        await Assert.ThrowsAsync<InvalidOperationException>(() => provider.GetAsync("retry"));
        await provider.SetAsync("bad-json", secret);
        Assert.Null(await provider.GetAsync<int?>("bad-json"));
        await Assert.ThrowsAnyAsync<Exception>(() => provider.SetAsync("write", new InvalidValue(secret)));

        Assert.Contains(logs, line => line.Contains("建立连接失败"));
        Assert.Contains(logs, line => line.Contains("反序列化失败"));
        Assert.DoesNotContain(logs, line => line.Contains(secret));
    }

    private sealed class InvalidValue
    {
        private readonly string _secret;
        public InvalidValue(string secret) => _secret = secret;
        public string Value => throw new InvalidOperationException(_secret);
        public override string ToString() => _secret;
    }

    private sealed class RecordingLogger<T> : ILogger<T>
    {
        private readonly List<string> _logs;
        public RecordingLogger(List<string> logs) => _logs = logs;
        IDisposable ILogger.BeginScope<TState>(TState state) => throw new NotSupportedException();
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                                Func<TState, Exception?, string> formatter)
        {
            _logs.Add(formatter(state, exception) + exception);
        }
    }
}
