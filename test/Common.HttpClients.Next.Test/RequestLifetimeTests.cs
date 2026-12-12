using Common.HttpClients.Next.Test.Helpers;
using Microsoft.Extensions.DependencyInjection;

namespace Common.HttpClients.Next.Test
{
    public class RequestLifetimeTests
    {
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task SlowBody_ShouldUseTotalTimeout(bool audit)
        {
            using var provider = BuildProvider((_, _) => Respond(new ControlledContent(
                token => Task.Delay(TimeSpan.FromSeconds(4), token))), audit, timeout: 1);

            var result = await GetHelper(provider).GetAsync<string>("slow").WaitAsync(TimeSpan.FromSeconds(3));

            AssertFallback(result);
        }

        [Fact]
        public async Task CancelDuringAudit_ShouldPropagateCancellation()
        {
            using var cancellation = new CancellationTokenSource();
            using var provider = BuildProvider((_, _) => Respond(new ControlledContent(token =>
            {
                cancellation.Cancel();
                return Task.Delay(TimeSpan.FromSeconds(4), token);
            })));

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                GetHelper(provider).GetAsync<string>("cancel", new HttpSendOptions { EnableRetry = false },
                    cancellation.Token).WaitAsync(TimeSpan.FromSeconds(2)));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task InterruptedBody_ShouldReturnFallbackWithoutReadingAgain(bool audit)
        {
            var reads = 0;
            using var provider = BuildProvider((_, _) => Respond(new ControlledContent(_ =>
            {
                Interlocked.Increment(ref reads);
                throw new IOException("模拟传输中断");
            })), audit);

            var result = await GetHelper(provider).GetAsync<string>("broken");

            AssertFallback(result);
            Assert.Equal(1, reads);
        }

        [Fact]
        public async Task StreamErrorBody_Interrupted_ShouldReturnFallback()
        {
            using var provider = BuildProvider((_, _) => Respond(
                new ControlledContent(_ => throw new IOException("模拟传输中断")), HttpStatusCode.BadRequest));

            AssertFallback(await GetHelper(provider).PostStreamAsync("broken", new { }));
        }

        [Fact]
        public async Task InterruptedSend_ShouldReturnFallbackForRawAndTypedRequests()
        {
            using var provider = BuildProvider((_, _) => throw new IOException("模拟连接中断"));
            var helper = GetHelper(provider);
            AssertFallback(await helper.GetAsync<string>("broken"));

            using var request = new HttpRequestMessage(HttpMethod.Get, "broken");
            using var response = await helper.SendAsync(request);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
            Assert.True(response.Headers.Contains("X-Fallback-Response"));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task ReturnedStream_ShouldForwardReadCancellation(bool useMemory)
        {
            using var cancellation = new CancellationTokenSource();
            using var provider = BuildProvider((_, _) => Respond(new StreamContent(new ControlledStream(async token =>
            {
                cancellation.Cancel();
                await Task.Delay(TimeSpan.FromSeconds(2), token);
                return 0;
            }))));
            var result = await GetHelper(provider).GetStreamAsync("stream");
            await using var stream = Assert.IsAssignableFrom<Stream>(result.Data);
            var buffer = new byte[1];
            var read = useMemory
                ? stream.ReadAsync(buffer.AsMemory(), cancellation.Token).AsTask()
                : stream.ReadAsync(buffer, 0, 1, cancellation.Token);

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => read);
        }

        [Fact]
        public async Task Download_LocalFileError_ShouldNotBeReportedAsTransportFailure()
        {
            var directory = Directory.CreateTempSubdirectory();
            try
            {
                using var provider = BuildProvider((_, _) => Respond(new StringContent("file")));
                var invalidTarget = Path.Combine(directory.FullName, "existing");
                Directory.CreateDirectory(invalidTarget);
                var error = await Record.ExceptionAsync(() => GetHelper(provider).DownloadFileAsync("file", invalidTarget));
                Assert.True(error is IOException or UnauthorizedAccessException);
                Assert.Empty(directory.GetFiles());
            }
            finally
            {
                directory.Delete(true);
            }
        }

        [Fact]
        public async Task OpenCircuit_ShouldReturnFallbackWithoutSendingAgain()
        {
            var sent = 0;
            using var provider = BuildProvider((_, _) =>
            {
                Interlocked.Increment(ref sent);
                return Respond(new StringContent("error"), HttpStatusCode.InternalServerError);
            }, audit: false);
            var helper = GetHelper(provider);

            // 使用实际策略触发熔断，避免只验证服务端返回的 500。
            for (var i = 0; i < 200; i++)
            {
                var result = await helper.GetAsync<string>("fail");
                if (result.IsFallbackResponse)
                {
                    AssertFallback(result);
                    Assert.Equal(i, sent);
                    return;
                }
                Assert.Equal(HttpStatusCode.InternalServerError, result.StatusCode);
            }
            Assert.Fail("连续失败未触发熔断");
        }

        [Fact]
        public async Task FullQueue_ShouldReturnFallback()
        {
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var provider = BuildProvider(async (_, token) =>
            {
                await release.Task.WaitAsync(token);
                return new HttpResponseMessage(HttpStatusCode.OK);
            }, audit: false);
            var helper = GetHelper(provider);
            // 一个请求占用许可，另外一百个请求占满等待队列。
            var pending = Enumerable.Range(0, 101).Select(_ => helper.GetAsync<string>("hold")).ToArray();
            try
            {
                AssertFallback(await helper.GetAsync<string>("overflow").WaitAsync(TimeSpan.FromSeconds(2)));
            }
            finally
            {
                release.SetResult();
                await Task.WhenAll(pending);
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task Download_TimeoutOrInterruption_ShouldPreserveOtherFiles(bool timeout)
        {
            var directory = Directory.CreateTempSubdirectory();
            var target = Path.Combine(directory.FullName, "result.bin");
            try
            {
                await File.WriteAllTextAsync(target, "original");
                await File.WriteAllTextAsync(target + ".downloading", "other");
                using var provider = BuildProvider((_, _) => Respond(new StreamContent(new ControlledStream(async token =>
                {
                    if (timeout)
                    {
                        await Task.Delay(TimeSpan.FromSeconds(2), token);
                        return 0;
                    }
                    throw new IOException("模拟传输中断");
                }))), timeout: 1);

                var result = await GetHelper(provider).DownloadFileAsync("file", target).WaitAsync(TimeSpan.FromSeconds(3));

                AssertFallback(result);
                Assert.Equal("original", await File.ReadAllTextAsync(target));
                Assert.Equal("other", await File.ReadAllTextAsync(target + ".downloading"));
                Assert.Equal(2, directory.GetFiles().Length);
            }
            finally
            {
                directory.Delete(true);
            }
        }

        [Fact]
        public async Task ConcurrentDownloads_ShouldOnlyCleanUpOwnTemporaryFile()
        {
            var directory = Directory.CreateTempSubdirectory();
            var target = Path.Combine(directory.FullName, "result.bin");
            using var cancellation = new CancellationTokenSource();
            var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var provider = BuildProvider((request, _) =>
                request.RequestUri?.AbsolutePath == "/first"
                    ? Respond(new StreamContent(new ControlledStream(async token =>
                    {
                        started.TrySetResult();
                        await Task.Delay(Timeout.Infinite, token);
                        return 0;
                    })))
                    : Respond(new StringContent("second")));
            var helper = GetHelper(provider);
            var first = helper.DownloadFileAsync("first", target, cancellation: cancellation.Token);
            try
            {
                await started.Task.WaitAsync(TimeSpan.FromSeconds(2));
                var second = await helper.DownloadFileAsync("second", target);
                Assert.True(second.IsSuccess);
                cancellation.Cancel();
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
                Assert.Equal("second", await File.ReadAllTextAsync(target));
                Assert.Single(directory.GetFiles());
            }
            finally
            {
                cancellation.Cancel();
                await Record.ExceptionAsync(() => first);
                directory.Delete(true);
            }
        }

        private sealed class ControlledStream(Func<CancellationToken, Task<int>> read) : MemoryStream
        {
            public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
                => new(read(cancellationToken));

            public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
                => read(cancellationToken);

            public override async Task CopyToAsync(Stream destination, int bufferSize, CancellationToken cancellationToken)
                => await read(cancellationToken);
        }

        private static ServiceProvider BuildProvider(
            Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler,
            bool audit = true, int timeout = 10)
        {
            var services = new ServiceCollection();
            services.AddHttpClientService("test", options =>
            {
                options.BaseAddress = "https://unit.test/";
                options.AuditLog = audit;
                options.Timeout = timeout;
                options.MaxRetryAttempts = 0;
                options.ConcurrencyLimit = 1;
            }).ConfigurePrimaryHttpMessageHandler(() => new DelegateHttpMessageHandler(handler));
            return services.BuildServiceProvider();
        }

        private static IHttpHelper GetHelper(IServiceProvider provider)
            => provider.GetRequiredService<IHttpHelperFactory>().CreateClient("test");

        private static Task<HttpResponseMessage> Respond(HttpContent content, HttpStatusCode status = HttpStatusCode.OK)
            => Task.FromResult(new HttpResponseMessage(status) { Content = content });

        private static void AssertFallback<T>(IHttpResult<T> result)
        {
            Assert.False(result.IsSuccess);
            Assert.True(result.IsFallbackResponse);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, result.StatusCode);
            Assert.Equal("Fallback: request failed.", result.RawBody);
        }

        private sealed class ControlledContent(Func<CancellationToken, Task> read) : HttpContent
        {
            protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
                => read(CancellationToken.None);

            protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context, CancellationToken token)
                => read(token);

            protected override bool TryComputeLength(out long length)
            {
                length = 0;
                return false;
            }
        }
    }
}
