using Polly.CircuitBreaker;
using Polly.RateLimiting;
using Polly.Timeout;
using System;
using System.IO;
using System.Net;
using System.Net.Http;

namespace Common.HttpClients
{
    internal static class HttpFallback
    {
        private const string Message = "Fallback: request failed.";

        // 调用方主动取消由入口单独判断，不能转为降级响应。
        internal static bool ShouldHandle(Exception? exception) =>
            exception is HttpRequestException or InvalidDataException or OperationCanceledException or TimeoutException
                or TimeoutRejectedException or BrokenCircuitException or RateLimiterRejectedException;

        internal static HttpResponseMessage CreateResponse() =>
            new(HttpStatusCode.ServiceUnavailable)
            {
                Content = new StringContent(Message),
                Headers = { { HttpClientHeaderNames.FallbackResponse, "true" } }
            };

        internal static IHttpResult<T> CreateResult<T>() =>
            HttpResult<T>.Fail(Message, HttpStatusCode.ServiceUnavailable, Message, isFallbackResponse: true);
    }
}
