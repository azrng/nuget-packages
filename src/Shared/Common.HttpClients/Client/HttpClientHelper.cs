using Common.HttpClients.Utils;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Polly;
using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Common.HttpClients
{
    /// <summary>
    /// 基于HttpClient的Http请求客户端，返回 <see cref="IHttpResult{T}"/> 结构化结果
    /// </summary>
    public class HttpClientHelper : IHttpHelper
    {
        private readonly HttpClient? _client;
        private readonly IHttpClientFactory? _httpClientFactory;
        private readonly string? _clientName;
        private readonly IOptions<HttpClientOptions>? _httpOptions;
        private readonly IOptionsMonitor<HttpClientOptions>? _optionsMonitor;
        private readonly ILogger<HttpClientHelper> _logger;

        /// <summary>
        /// 直接持有调用方提供的 <see cref="HttpClient"/> 初始化（客户端生命周期由调用方管理）
        /// </summary>
        public HttpClientHelper(HttpClient client, ILogger<HttpClientHelper> logger, IOptions<HttpClientOptions> httpConfig)
        {
            if (client == null)
            {
                throw new ArgumentNullException(nameof(client));
            }

            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _client = client;
            _httpOptions = httpConfig ?? throw new ArgumentNullException(nameof(httpConfig));
        }

        /// <summary>
        /// 每次请求从 <see cref="IHttpClientFactory"/> 现取命名客户端初始化（DI 默认路径）：
        /// 跟随工厂的 handler 轮换感知 DNS / 证书变更，options 热更新即时生效
        /// </summary>
        public HttpClientHelper(string name, IHttpClientFactory httpClientFactory, ILogger<HttpClientHelper> logger,
                                IOptionsMonitor<HttpClientOptions> optionsMonitor)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new ArgumentNullException(nameof(name));
            }

            if (httpClientFactory == null)
            {
                throw new ArgumentNullException(nameof(httpClientFactory));
            }

            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            if (optionsMonitor == null)
            {
                throw new ArgumentNullException(nameof(optionsMonitor));
            }

            _clientName = name;
            _httpClientFactory = httpClientFactory;
            _optionsMonitor = optionsMonitor;
        }

        public async Task<IHttpResult<Stream>> GetStreamAsync(string url, HttpSendOptions? opt = null,
                                                              CancellationToken cancellation = default)
        {
            var fullUrl = QueryStringBuilder.AppendQuery(url, opt?.Query);
            using var request = CreateRequestMessage(HttpMethod.Get, fullUrl, opt?.Headers);
            return await SendForResultAsync<Stream>(request, fullUrl, opt, cancellation, OpenResponseStreamAsync)
                .ConfigureAwait(false);
        }

        public async Task<IHttpResult<T>> GetAsync<T>(string url, HttpSendOptions? opt = null, CancellationToken cancellation = default)
        {
            var fullUrl = QueryStringBuilder.AppendQuery(url, opt?.Query);
            using var request = CreateRequestMessage(HttpMethod.Get, fullUrl, opt?.Headers);
            return await SendForResultAsync<T>(request, fullUrl, opt, cancellation).ConfigureAwait(false);
        }

        public async Task<IHttpResult<T>> PostAsync<T>(string url, object data, HttpSendOptions? opt = null,
                                                       CancellationToken cancellation = default)
        {
            var fullUrl = QueryStringBuilder.AppendQuery(url, opt?.Query);
            var jsonData = data is string ? data.ToString() : JsonHelper.ToJson(data, GetOptions().JsonNamingPolicy);
            using var content = new StringContent(jsonData ?? string.Empty, Encoding.UTF8, "application/json");
            using var request = CreateRequestMessage(HttpMethod.Post, fullUrl, opt?.Headers, content);
            return await SendForResultAsync<T>(request, fullUrl, opt, cancellation).ConfigureAwait(false);
        }

        public async Task<IHttpResult<T>> PostFormDataAsync<T>(string url, IEnumerable<KeyValuePair<string, string>> data,
                                                               HttpSendOptions? opt = null, CancellationToken cancellation = default)
        {
            var fullUrl = QueryStringBuilder.AppendQuery(url, opt?.Query);
            using var httpContent = new FormUrlEncodedContent(data);
            using var request = CreateRequestMessage(HttpMethod.Post, fullUrl, opt?.Headers, httpContent);
            return await SendForResultAsync<T>(request, fullUrl, opt, cancellation).ConfigureAwait(false);
        }

        public Task<IHttpResult<T>> PostFormUrlEncodedAsync<T>(string url, IEnumerable<KeyValuePair<string, string>> data,
                                                               HttpSendOptions? opt = null, CancellationToken cancellation = default)
        {
            return PostFormDataAsync<T>(url, data, opt, cancellation);
        }

        public async Task<IHttpResult<Stream>> PostStreamAsync(string url, object data, HttpSendOptions? opt = null,
                                                               CancellationToken cancellation = default)
        {
            var fullUrl = QueryStringBuilder.AppendQuery(url, opt?.Query);
            var jsonData = data is string ? data.ToString() : JsonHelper.ToJson(data, GetOptions().JsonNamingPolicy);
            using var content = new StringContent(jsonData ?? string.Empty, Encoding.UTF8, "application/json");
            using var request = CreateRequestMessage(HttpMethod.Post, fullUrl, opt?.Headers, content);
            return await SendForResultAsync<Stream>(request, fullUrl, opt, cancellation, OpenResponseStreamAsync)
                .ConfigureAwait(false);
        }

        public async Task<IHttpResult<T>> PostFormDataAsync<T>(string url, MultipartFormDataContent data, HttpSendOptions? opt = null,
                                                               CancellationToken cancellation = default)
        {
            var fullUrl = QueryStringBuilder.AppendQuery(url, opt?.Query);
            using var request = CreateRequestMessage(HttpMethod.Post, fullUrl, opt?.Headers, data);
            return await SendForResultAsync<T>(request, fullUrl, opt, cancellation).ConfigureAwait(false);
        }

        public async Task<IHttpResult<T>> PostSoapAsync<T>(string url, string xmlData, HttpSendOptions? opt = null,
                                                           CancellationToken cancellation = default)
        {
            var fullUrl = QueryStringBuilder.AppendQuery(url, opt?.Query);
            using var content = new StringContent(xmlData ?? string.Empty, Encoding.UTF8, "application/soap+xml");
            using var request = CreateRequestMessage(HttpMethod.Post, fullUrl, opt?.Headers, content);
            return await SendForResultAsync<T>(request, fullUrl, opt, cancellation).ConfigureAwait(false);
        }

        public async Task<IHttpResult<T>> PostFormDataAsync<T>(string url, string parameter, Stream stream, string fileName,
                                                               HttpSendOptions? opt = null, CancellationToken cancellation = default)
        {
            var fullUrl = QueryStringBuilder.AppendQuery(url, opt?.Query);
            using var formData = new MultipartFormDataContent();
            using var byteContent = new StreamContent(stream);
            byteContent.Headers.ContentDisposition = new ContentDispositionHeaderValue("form-data")
                                                     {
                                                         Name = parameter, FileName = fileName
                                                     };
            formData.Add(byteContent);

            using var request = CreateRequestMessage(HttpMethod.Post, fullUrl, opt?.Headers, formData);
            return await SendForResultAsync<T>(request, fullUrl, opt, cancellation).ConfigureAwait(false);
        }

        public async Task<IHttpResult<T>> PutAsync<T>(string url, object data, HttpSendOptions? opt = null,
                                                      CancellationToken cancellation = default)
        {
            var fullUrl = QueryStringBuilder.AppendQuery(url, opt?.Query);
            var jsonData = data is string ? data.ToString() : JsonHelper.ToJson(data, GetOptions().JsonNamingPolicy);
            using var content = new StringContent(jsonData ?? string.Empty, Encoding.UTF8, "application/json");
            using var request = CreateRequestMessage(HttpMethod.Put, fullUrl, opt?.Headers, content);
            return await SendForResultAsync<T>(request, fullUrl, opt, cancellation).ConfigureAwait(false);
        }

        public async Task<IHttpResult<T>> DeleteAsync<T>(string url, HttpSendOptions? opt = null, CancellationToken cancellation = default)
        {
            var fullUrl = QueryStringBuilder.AppendQuery(url, opt?.Query);
            using var request = CreateRequestMessage(HttpMethod.Delete, fullUrl, opt?.Headers);
            return await SendForResultAsync<T>(request, fullUrl, opt, cancellation).ConfigureAwait(false);
        }

        public async Task<IHttpResult<T>> DeleteAsync<T>(string url, object data, HttpSendOptions? opt = null,
                                                         CancellationToken cancellation = default)
        {
            var fullUrl = QueryStringBuilder.AppendQuery(url, opt?.Query);
            var jsonData = data is string ? data.ToString() : JsonHelper.ToJson(data, GetOptions().JsonNamingPolicy);
            using var content = new StringContent(jsonData ?? string.Empty, Encoding.UTF8, "application/json");
            using var request = CreateRequestMessage(HttpMethod.Delete, fullUrl, opt?.Headers, content);
            return await SendForResultAsync<T>(request, fullUrl, opt, cancellation).ConfigureAwait(false);
        }

        public async Task<IHttpResult<T>> PatchAsync<T>(string url, object data, HttpSendOptions? opt = null,
                                                        CancellationToken cancellation = default)
        {
            var fullUrl = QueryStringBuilder.AppendQuery(url, opt?.Query);
            var jsonData = data is string ? data.ToString() : JsonHelper.ToJson(data, GetOptions().JsonNamingPolicy);
            using var content = new StringContent(jsonData ?? string.Empty, Encoding.UTF8, "application/json");
            using var request = CreateRequestMessage(HttpMethod.Patch, fullUrl, opt?.Headers, content);
            return await SendForResultAsync<T>(request, fullUrl, opt, cancellation).ConfigureAwait(false);
        }

        public async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation = default)
        {
            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            using var timeout = CreateRequestTimeout(cancellation);
            try
            {
                return await GetClient().SendAsync(request, timeout.Token).ConfigureAwait(false);
            }
            catch (Exception ex) when (HttpFallback.ShouldHandle(ex) || ex is IOException)
            {
                cancellation.ThrowIfCancellationRequested();
                return HttpFallback.CreateResponse();
            }
        }

        public async Task<IHttpResult<DownloadResult>> DownloadFileAsync(string url, string filePath, HttpSendOptions? opt = null,
                                                                         CancellationToken cancellation = default)
        {
            var fullUrl = QueryStringBuilder.AppendQuery(url, opt?.Query);
            using var request = CreateRequestMessage(HttpMethod.Get, fullUrl, opt?.Headers);
            return await SendForResultAsync<DownloadResult>(request, fullUrl, opt, cancellation,
                (response, token) => SaveFileAsync(response, filePath, token)).ConfigureAwait(false);
        }

        private CancellationTokenSource CreateRequestTimeout(CancellationToken cancellation)
        {
            // Polly 在收到响应头后即退出，外层令牌还需覆盖审计、缓冲和下载。
            var duration = TimeSpan.FromSeconds(GetOptions().Timeout);
            var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            timeout.CancelAfter(duration);
            return timeout;
        }

        private async Task<IHttpResult<T>> SendForResultAsync<T>(HttpRequestMessage request, string url,
            HttpSendOptions? opt, CancellationToken cancellation,
            Func<HttpResponseMessage, CancellationToken, Task<T>>? readStream = null)
        {
            using var timeout = CreateRequestTimeout(cancellation);
            var token = timeout.Token;
            var completion = HttpCompletionOption.ResponseContentRead;
            if (readStream != null)
            {
                request.Options.Set(HttpClientRequestOptionKeys.SkipResponseBodyAudit, true);
                completion = HttpCompletionOption.ResponseHeadersRead;
            }

            HttpResponseMessage? response = null;
            try
            {
                response = await SendCoreAsync(request, token, completion, opt).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                if (readStream == null || !response.IsSuccessStatusCode)
                {
                    return await ConvertResponseResult<T>(response, url, token).ConfigureAwait(false);
                }

                var data = await readStream(response, token).ConfigureAwait(false);
                var statusCode = response.StatusCode;
                // 返回流时由调用方释放响应，文件下载和其余路径均在此处释放。
                if (data is ResponseStream)
                {
                    response = null;
                }
                return HttpResult<T>.Success(data, statusCode, null);
            }
            // 已收到响应后还可能写入本地文件，不能将磁盘异常一并降级。
            catch (Exception ex) when (HttpFallback.ShouldHandle(ex) || (response == null && ex is IOException))
            {
                cancellation.ThrowIfCancellationRequested();
                return HttpFallback.CreateResult<T>();
            }
            finally
            {
                response?.Dispose();
            }
        }

        private static async Task<Stream> OpenResponseStreamAsync(HttpResponseMessage response, CancellationToken token)
        {
            var stream = await ReadBodyStreamAsync(response, token).ConfigureAwait(false);
            return new ResponseStream(stream, response);
        }

        private static async Task<Stream> ReadBodyStreamAsync(HttpResponseMessage response, CancellationToken token)
        {
            try
            {
                var stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                return stream;
            }
            catch (IOException ex)
            {
                throw new HttpRequestException("打开响应流失败", ex);
            }
        }

        private async Task<DownloadResult> SaveFileAsync(HttpResponseMessage response, string filePath, CancellationToken token)
        {
            var directory = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            // 同目录独占创建，只有成功创建之后才有权清理该文件。
            var tempPath = Path.Combine(directory ?? string.Empty, $"{Guid.NewGuid():N}.downloading");
            var file = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true);
            try
            {
                long fileSize;
                await using (file.ConfigureAwait(false))
                {
                    var source = await ReadBodyStreamAsync(response, token).ConfigureAwait(false);
                    await CopyDownloadAsync(source, file, token).ConfigureAwait(false);
                    fileSize = file.Length;
                }

                token.ThrowIfCancellationRequested();
                File.Move(tempPath, filePath, true);
                return new DownloadResult { FilePath = filePath, FileSize = fileSize };
            }
            catch
            {
                try
                {
                    File.Delete(tempPath);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    _logger.LogWarning(ex, "清理下载临时文件失败");
                }

                throw;
            }
        }

        private static async Task CopyDownloadAsync(Stream source, Stream destination, CancellationToken token)
        {
            var buffer = ArrayPool<byte>.Shared.Rent(81920);
            try
            {
                while (true)
                {
                    int count;
                    try
                    {
                        count = await source.ReadAsync(buffer.AsMemory(), token).ConfigureAwait(false);
                    }
                    catch (IOException ex)
                    {
                        // 只将网络读取中断归为传输失败，磁盘写入错误保留原异常。
                        throw new HttpRequestException("下载响应体中断", ex);
                    }

                    if (count == 0)
                    {
                        break;
                    }
                    await destination.WriteAsync(buffer.AsMemory(0, count), token).ConfigureAwait(false);
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }

        private async Task<IHttpResult<T>> ConvertResponseResult<T>(HttpResponseMessage response, string url,
                                                                    CancellationToken cancellation)
        {
            var isFallback = IsFallbackResponse(response);
            var statusCode = response.StatusCode;
            var rawBody = await response.Content.ReadAsStringAsync(cancellation).ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogError("API:{Url} error: {StatusCode} - {ErrorContent}", url, (int)statusCode, rawBody);
                return HttpResult<T>.Fail(rawBody, statusCode, rawBody, isFallback);
            }

            // T 为 string 时原样返回响应体（含空串），保持字符串语义一致；
            // 仅反序列化对象时，空响应体才返回 default(T)
            if (typeof(T) == typeof(string))
            {
                return HttpResult<T>.Success((T)(object)rawBody, statusCode, rawBody);
            }

            if (string.IsNullOrEmpty(rawBody))
            {
                return HttpResult<T>.Success(default, statusCode, rawBody);
            }

            // 响应体不是合法 JSON / 与 T 不匹配时按失败结果返回，保持结果对象模型一致；
            // 仅捕获 JsonException，T 不受支持等编码错误仍抛出
            try
            {
                var options = GetOptions();
                var data = JsonHelper.ToObject<T>(rawBody, options.JsonNamingPolicy, options.PropertyNameCaseInsensitive);
                return HttpResult<T>.Success(data, statusCode, rawBody);
            }
            catch (JsonException ex)
            {
                _logger.LogError(ex, "API:{Url} response deserialization failed", url);
                return HttpResult<T>.Fail($"响应体反序列化失败: {ex.Message}", statusCode, rawBody, isFallbackResponse: false);
            }
        }

        private HttpRequestMessage CreateRequestMessage(HttpMethod method, string url,
                                                        HttpHeaders? headers, HttpContent? content = null)
        {
            ValidateUrl(url);

            var request = new HttpRequestMessage(method, url) { Content = content };

            if (headers == null || headers.Count == 0)
            {
                return request;
            }

            foreach (var (key, values) in headers)
            {
                if (string.IsNullOrWhiteSpace(key))
                {
                    continue;
                }

                if (string.Equals(key, "Content-Type", StringComparison.OrdinalIgnoreCase))
                {
                    if (content != null && values.Count > 0)
                    {
                        // Content-Type 是单值头，按 HttpHeaders 的单值读取约定取首值并替换默认值。
                        content.Headers.ContentType = ResolveContentType(content, values[0]);
                    }
                    continue;
                }

                if (!request.Headers.TryAddWithoutValidation(key, values))
                {
                    request.Content?.Headers.TryAddWithoutValidation(key, values);
                }
            }

            return request;
        }

        private static MediaTypeHeaderValue ResolveContentType(HttpContent content, string value)
        {
            var contentType = MediaTypeHeaderValue.Parse(value);
            if (content is not MultipartFormDataContent ||
                !string.Equals(contentType.MediaType, "multipart/form-data", StringComparison.OrdinalIgnoreCase))
            {
                return contentType;
            }

            // multipart 分隔符由实际请求体决定，调用方省略或传错时仍须保持一致。
            static bool IsBoundary(NameValueHeaderValue parameter) =>
                parameter.Name.Equals("boundary", StringComparison.OrdinalIgnoreCase);

            var boundary = content.Headers.ContentType?.Parameters.FirstOrDefault(IsBoundary);
            if (boundary != null)
            {
                foreach (var supplied in contentType.Parameters.Where(IsBoundary).ToArray())
                {
                    contentType.Parameters.Remove(supplied);
                }
                contentType.Parameters.Add(boundary);
            }
            return contentType;
        }

        private Task<HttpResponseMessage> SendCoreAsync(HttpRequestMessage request, CancellationToken cancellation,
                                                        HttpCompletionOption completionOption, HttpSendOptions? opt)
        {
            // 每次请求现取客户端（工厂以 disposeHandler:false 包装，由工厂统一管理 handler 生命周期）；
            // 缓存客户端会使工厂的 handler 轮换失效，长驻服务将无法感知 DNS / 证书变更
            if (opt?.EnableRetry == false)
            {
                return SendWithoutRetryAsync(request, completionOption, cancellation);
            }

            return GetClient().SendAsync(request, completionOption, cancellation);
        }

        private HttpClient GetClient()
        {
            if (_client != null)
            {
                return _client;
            }

            // 命名客户端必须每次从工厂获取，以保留 handler 轮换能力。
            return _httpClientFactory!.CreateClient(_clientName!);
        }

        private HttpClientOptions GetOptions()
        {
            if (_httpOptions != null)
            {
                return _httpOptions.Value;
            }

            // 命名客户端读取 monitor，确保 options 热更新即时生效。
            return _optionsMonitor!.Get(_clientName);
        }

        /// <summary>
        /// 调用点级禁用重试：预置携带 SuppressRetry 标记的 ResilienceContext，
        /// ResilienceHandler（8.0.0 与 9.0+ 行为一致）复用预置 context 且不归还，
        /// 重试谓词经 args.Context 读到标记后跳过重试；context 由此处负责归还
        /// </summary>
        private async Task<HttpResponseMessage> SendWithoutRetryAsync(HttpRequestMessage request,
                                                                      HttpCompletionOption completionOption,
                                                                      CancellationToken cancellation)
        {
            var context = ResilienceContextPool.Shared.Get(cancellation);
            context.Properties.Set(HttpClientResilienceKeys.SuppressRetry, true);
            request.SetResilienceContext(context);

            try
            {
                return await GetClient().SendAsync(request, completionOption, cancellation).ConfigureAwait(false);
            }
            finally
            {
                request.SetResilienceContext(null);
                ResilienceContextPool.Shared.Return(context);
            }
        }

        private static bool IsFallbackResponse(HttpResponseMessage response)
        {
            return response.Headers.Contains(HttpClientHeaderNames.FallbackResponse);
        }

        private static void ValidateUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url))
            {
                throw new ArgumentNullException(nameof(url), "api url cannot be empty");
            }
        }
    }
}
