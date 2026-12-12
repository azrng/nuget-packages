using Common.HttpClients.Next.Test.Helpers;
using Microsoft.Extensions.DependencyInjection;
using System.IO.Compression;

namespace Common.HttpClients.Next.Test
{
    public class ResponseCompressionTests
    {
        private const string Json = "{\"message\":\"压缩响应\"}";

        [Theory]
        [InlineData("gzip", true)]
        [InlineData("br", false)]
        public async Task GetAsync_CompressedJson_ShouldNegotiateAndDecode(string encoding, bool audit)
        {
            var payload = Compress(encoding);
            await using var server = new ScriptedHttpListenerServer(context =>
            {
                var accepted = context.Request.Headers["Accept-Encoding"]?.Split(',', StringSplitOptions.TrimEntries);
                if (accepted == null || !accepted.Contains(encoding))
                {
                    return ScriptedHttpListenerServer.WriteResponseAsync(context, HttpStatusCode.NotAcceptable, "缺少压缩协商");
                }

                return WritePayloadAsync(context, payload, encoding);
            });
            var services = new ServiceCollection();
            services.AddHttpClientService(options => options.AuditLog = audit);
            using var provider = services.BuildServiceProvider();
            var helper = provider.GetRequiredService<IHttpHelper>();

            var result = await helper.GetAsync<JsonElement>(server.BaseUrl);

            Assert.True(result.IsSuccess, result.ErrorMessage);
            Assert.Equal("压缩响应", result.Data.GetProperty("message").GetString());
            Assert.Equal(Json, result.RawBody);
        }

        [Theory]
        [InlineData("gzip")]
        [InlineData("br")]
        public async Task GetStreamAsync_UnsolicitedEncoding_ShouldDecodeUnlessHandlerOptsOut(string encoding)
        {
            var payload = Compress(encoding);
            await using var server = new ScriptedHttpListenerServer(context => WritePayloadAsync(context, payload, encoding));
            var services = new ServiceCollection();
            services.AddHttpClientService("decoded", _ => { });
            services.AddHttpClientService("raw", _ => { })
                .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AutomaticDecompression = DecompressionMethods.None });
            using var provider = services.BuildServiceProvider();
            var factory = provider.GetRequiredService<IHttpHelperFactory>();

            var decoded = await factory.CreateClient("decoded").GetStreamAsync(server.BaseUrl);
            using var reader = new StreamReader(Assert.IsAssignableFrom<Stream>(decoded.Data));
            Assert.Equal(Json, await reader.ReadToEndAsync());

            var raw = await factory.CreateClient("raw").GetStreamAsync(server.BaseUrl);
            await using var stream = Assert.IsAssignableFrom<Stream>(raw.Data);
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer);
            Assert.Equal(payload, buffer.ToArray());
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task GetAsync_CorruptGzip_ShouldReturnFallback(bool audit)
        {
            await using var server = new ScriptedHttpListenerServer(context =>
                WritePayloadAsync(context, Encoding.UTF8.GetBytes("损坏的压缩内容"), "gzip"));
            var services = new ServiceCollection();
            services.AddHttpClientService(options => options.AuditLog = audit);
            using var provider = services.BuildServiceProvider();

            var result = await provider.GetRequiredService<IHttpHelper>().GetAsync<string>(server.BaseUrl);

            Assert.False(result.IsSuccess);
            Assert.True(result.IsFallbackResponse);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, result.StatusCode);
        }

        [Fact]
        public async Task SendAsync_GzipFileWithoutContentEncoding_ShouldPreserveFileBytes()
        {
            var payload = Compress("gzip");
            await using var server = new ScriptedHttpListenerServer(context => WritePayloadAsync(context, payload, null));
            var services = new ServiceCollection();
            services.AddHttpClientService();
            using var provider = services.BuildServiceProvider();
            using var request = new HttpRequestMessage(HttpMethod.Get, server.BaseUrl);

            using var response = await provider.GetRequiredService<IHttpHelper>().SendAsync(request);

            Assert.Equal(payload, await response.Content.ReadAsByteArrayAsync());
        }

        private static byte[] Compress(string encoding)
        {
            using var output = new MemoryStream();
            using (Stream compressor = encoding == "gzip"
                       ? new GZipStream(output, CompressionLevel.Fastest, leaveOpen: true)
                       : new BrotliStream(output, CompressionLevel.Fastest, leaveOpen: true))
            {
                compressor.Write(Encoding.UTF8.GetBytes(Json));
            }
            return output.ToArray();
        }

        private static async Task WritePayloadAsync(HttpListenerContext context, byte[] payload, string? encoding)
        {
            using var response = context.Response;
            response.ContentType = encoding == null ? "application/gzip" : "application/json";
            if (encoding != null)
            {
                response.Headers["Content-Encoding"] = encoding;
            }
            response.ContentLength64 = payload.Length;
            await response.OutputStream.WriteAsync(payload);
        }
    }
}
