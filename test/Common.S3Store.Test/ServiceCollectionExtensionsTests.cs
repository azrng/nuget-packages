using System.Net;
using Amazon.Runtime;
using Amazon.S3;
using Azrng.S3Store;
using Microsoft.Extensions.DependencyInjection;

namespace Common.S3Store.Test;

public class ServiceCollectionExtensionsTests
{
    [Fact]
    public void AddS3Store_WithoutLogging_ResolvesSingleton()
    {
        var services = new ServiceCollection();
        services.AddS3Store("http://test:mock@localhost:9101");
        using var provider = services.BuildServiceProvider();

        var store = provider.GetRequiredService<IStore>();
        Assert.Same(store, provider.GetRequiredService<IStore>());
    }

    [Fact]
    public async Task AddS3Store_MultipleConnections_KeepTheirOwnClientAndProtocol()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        // 外部配置和带键客户端不应改变每次注册的客户端与配置的对应关系。
        services.AddSingleton(new GlobalConfig { UseHttps = true });
        services.AddKeyedSingleton<IAmazonS3>("other", (_, _) => throw new InvalidOperationException());
        services.AddS3Store("http://test:mock@localhost:9101");
        services.AddS3Store(options =>
        {
            options.Url = "https://localhost:9102";
            options.AccessKey = "test";
            options.SecretKey = "mock";
            options.AllowInsecureTls = false;
            options.AutoCreateBucket = false;
        });
        using var provider = services.BuildServiceProvider();
        var clients = provider.GetServices<IAmazonS3>().ToArray();
        var stores = provider.GetServices<IStore>().ToArray();
        Assert.Equal(2, clients.Length);
        Assert.Equal(2, stores.Length);
        Assert.Same(stores[1], provider.GetRequiredService<IStore>());

        // 只替换传输层，保留 SDK 的端点选择、请求构造和签名流程。
        var first = new LocalHttpFactory();
        var second = new LocalHttpFactory();
        ((AmazonS3Config)clients[0].Config).HttpClientFactory = first;
        ((AmazonS3Config)clients[1].Config).HttpClientFactory = second;

        var firstUrl = await stores[0].GetFileUrlAsync("sample-bucket", "item", 60);
        var secondUrl = await stores[1].GetFileUrlAsync("sample-bucket", "item", 60);
        Assert.StartsWith("http://localhost:9101/", firstUrl);
        Assert.StartsWith("https://localhost:9102/", secondUrl);
        Assert.Equal(1, first.Count);
        Assert.Equal(1, second.Count);
    }

    private sealed class LocalHttpFactory : HttpClientFactory
    {
        public int Count { get; private set; }

        public override bool UseSDKHttpClientCaching(IClientConfig clientConfig) => false;

        public override HttpClient CreateHttpClient(IClientConfig clientConfig) => new(new Handler(this));

        private sealed class Handler(LocalHttpFactory factory) : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                factory.Count++;
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { RequestMessage = request });
            }
        }
    }
}
