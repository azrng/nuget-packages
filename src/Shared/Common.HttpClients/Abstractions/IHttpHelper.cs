using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Common.HttpClients
{
    /// <summary>
    /// HTTP 请求客户端。超时、熔断、并发拒绝或传输中断时返回 503 降级响应，调用方主动取消时抛出
    /// <see cref="System.OperationCanceledException"/>。流交付后的读取和取消由调用方负责。
    /// </summary>
    public interface IHttpHelper
    {
        /// <summary>
        /// Get请求获取文件流（响应头到达即返回，响应体不整体缓冲，适用于大响应体；流释放时自动释放响应）
        /// </summary>
        /// <param name="url">请求地址</param>
        /// <param name="opt">请求选项（查询参数、请求头）</param>
        /// <param name="cancellation"></param>
        /// <returns>包含流的HttpResult</returns>
        Task<IHttpResult<Stream>> GetStreamAsync(string url, HttpSendOptions? opt = null,
                                                 CancellationToken cancellation = default);

        /// <summary>
        /// GET请求返回自定义内容（T 为 string 时返回原始响应体）
        /// </summary>
        /// <typeparam name="T">响应内容</typeparam>
        /// <param name="url">请求地址</param>
        /// <param name="opt">请求选项（查询参数、请求头）</param>
        /// <param name="cancellation"></param>
        /// <returns>包含反序列化对象的HttpResult</returns>
        Task<IHttpResult<T>> GetAsync<T>(string url, HttpSendOptions? opt = null, CancellationToken cancellation = default);

        /// <summary>
        /// POST请求返回自定义内容（data 为字符串时按原始 JSON 发送；T 为 string 时返回原始响应体）
        /// </summary>
        /// <typeparam name="T">返回的结果</typeparam>
        /// <param name="url">请求地址</param>
        /// <param name="data">请求的数据（字符串、对象）</param>
        /// <param name="opt">请求选项（查询参数、请求头）</param>
        /// <param name="cancellation"></param>
        /// <returns>包含反序列化对象的HttpResult</returns>
        Task<IHttpResult<T>> PostAsync<T>(string url, object data, HttpSendOptions? opt = null, CancellationToken cancellation = default);

        /// <summary>
        /// post传递application/x-www-form-urlencoded表单文本参数
        /// </summary>
        /// <typeparam name="T">返回的结果</typeparam>
        /// <param name="url">请求地址</param>
        /// <param name="data">请求的数据</param>
        /// <param name="opt">请求选项（查询参数、请求头）</param>
        /// <param name="cancellation"></param>
        /// <returns>包含反序列化对象的HttpResult</returns>
        /// <remarks>postman=>body=>x-www-form-urlencoded；OAuth token 端点等标准表单场景</remarks>
        Task<IHttpResult<T>> PostFormDataAsync<T>(string url, IEnumerable<KeyValuePair<string, string>> data,
                                                  HttpSendOptions? opt = null, CancellationToken cancellation = default);

        /// <summary>
        /// post传递application/x-www-form-urlencoded表单文本参数（<see cref="PostFormDataAsync{T}"/> 键值对重载的显式命名版本）
        /// </summary>
        /// <typeparam name="T">返回的结果</typeparam>
        /// <param name="url">请求地址</param>
        /// <param name="data">请求的数据</param>
        /// <param name="opt">请求选项（查询参数、请求头）</param>
        /// <param name="cancellation"></param>
        /// <returns>包含反序列化对象的HttpResult</returns>
        /// <remarks>postman=>body=>x-www-form-urlencoded；与 multipart 的 PostFormDataAsync 重载区分，OAuth token 端点等标准表单场景</remarks>
        Task<IHttpResult<T>> PostFormUrlEncodedAsync<T>(string url, IEnumerable<KeyValuePair<string, string>> data,
                                                        HttpSendOptions? opt = null, CancellationToken cancellation = default);

        /// <summary>
        /// post传递multipart/form-data文件(特定场景，参数只有一个文件)
        /// </summary>
        /// <typeparam name="T">返回的结果</typeparam>
        /// <param name="url">请求地址</param>
        /// <param name="parameter">参数名</param>
        /// <param name="stream">文件流</param>
        /// <param name="fileName">文件名</param>
        /// <param name="opt">请求选项（查询参数、请求头）</param>
        /// <param name="cancellation"></param>
        /// <returns>包含反序列化对象的HttpResult</returns>
        /// <remarks>postman=>body=>form-data（multipart）</remarks>
        Task<IHttpResult<T>> PostFormDataAsync<T>(string url, string parameter, Stream stream, string fileName,
                                                  HttpSendOptions? opt = null, CancellationToken cancellation = default);

        /// <summary>
        /// post传递multipart/form-data参数(支持上传文件)
        /// </summary>
        /// <typeparam name="T">返回的结果</typeparam>
        /// <param name="url">请求地址</param>
        /// <param name="data">请求的数据</param>
        /// <param name="opt">请求选项（查询参数、请求头）</param>
        /// <param name="cancellation"></param>
        /// <returns>包含反序列化对象的HttpResult</returns>
        /// <remarks>postman=>body=>form-data（multipart）</remarks>
        Task<IHttpResult<T>> PostFormDataAsync<T>(string url, MultipartFormDataContent data, HttpSendOptions? opt = null,
                                                  CancellationToken cancellation = default);

        /// <summary>
        /// post调用soap接口参数
        /// </summary>
        /// <param name="url">请求地址</param>
        /// <param name="xmlData">请求的数据</param>
        /// <param name="opt">请求选项（查询参数、请求头）</param>
        /// <param name="cancellation"></param>
        /// <returns>包含反序列化对象的HttpResult</returns>
        /// <remarks>postman=>body=>xml</remarks>
        Task<IHttpResult<T>> PostSoapAsync<T>(string url, string xmlData, HttpSendOptions? opt = null,
                                              CancellationToken cancellation = default);

        /// <summary>
        /// POST 请求以流式读取响应体（分页拉取大响应体场景：响应头到达即返回，响应体由调用方按需读取，不整体缓冲）
        /// </summary>
        /// <param name="url">请求地址</param>
        /// <param name="data">请求的数据（字符串按原始 JSON 发送、对象序列化为 JSON）</param>
        /// <param name="opt">请求选项（查询参数、请求头）</param>
        /// <param name="cancellation"></param>
        /// <returns>包含流的HttpResult</returns>
        Task<IHttpResult<Stream>> PostStreamAsync(string url, object data, HttpSendOptions? opt = null,
                                                  CancellationToken cancellation = default);

        /// <summary>
        /// PUT请求返回自定义内容
        /// </summary>
        /// <typeparam name="T">返回的结果</typeparam>
        /// <param name="url">请求地址</param>
        /// <param name="data">json字符串</param>
        /// <param name="opt">请求选项（查询参数、请求头）</param>
        /// <param name="cancellation"></param>
        /// <returns>包含反序列化对象的HttpResult</returns>
        Task<IHttpResult<T>> PutAsync<T>(string url, object data, HttpSendOptions? opt = null,
                                         CancellationToken cancellation = default);

        /// <summary>
        /// Delete请求返回自定义内容（T 为 string 时返回原始响应体）
        /// </summary>
        /// <typeparam name="T">响应内容</typeparam>
        /// <param name="url">请求地址</param>
        /// <param name="opt">请求选项（查询参数、请求头）</param>
        /// <param name="cancellation"></param>
        /// <returns>包含反序列化对象的HttpResult</returns>
        Task<IHttpResult<T>> DeleteAsync<T>(string url, HttpSendOptions? opt = null, CancellationToken cancellation = default);

        /// <summary>
        /// Delete请求携带JSON请求体返回自定义内容（data 为字符串时按原始 JSON 发送；T 为 string 时返回原始响应体）
        /// </summary>
        /// <typeparam name="T">返回的结果</typeparam>
        /// <param name="url">请求地址</param>
        /// <param name="data">请求的数据（字符串、对象），适用于批量删除、删除注明原因等需要 body 的场景</param>
        /// <param name="opt">请求选项（查询参数、请求头）</param>
        /// <param name="cancellation"></param>
        /// <returns>包含反序列化对象的HttpResult</returns>
        Task<IHttpResult<T>> DeleteAsync<T>(string url, object data, HttpSendOptions? opt = null,
                                            CancellationToken cancellation = default);

        /// <summary>
        /// Patch请求返回自定义内容
        /// </summary>
        /// <typeparam name="T">响应内容</typeparam>
        /// <param name="url">请求地址</param>
        /// <param name="data">参数</param>
        /// <param name="opt">请求选项（查询参数、请求头）</param>
        /// <param name="cancellation"></param>
        /// <returns>包含反序列化对象的HttpResult</returns>
        Task<IHttpResult<T>> PatchAsync<T>(string url, object data, HttpSendOptions? opt = null,
                                           CancellationToken cancellation = default);

        /// <summary>
        /// 底层逃生舱口，直接发送原始 HttpRequestMessage，返回原始 HttpResponseMessage（调用方自行处理响应与状态码）
        /// </summary>
        /// <param name="request"></param>
        /// <param name="cancellation"></param>
        /// <returns>原始HttpResponseMessage</returns>
        Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation = default);

        /// <summary>
        /// 下载到同目录的独立临时文件，完成后替换目标文件。本地文件操作失败时抛出相应异常。
        /// </summary>
        /// <param name="url">下载地址</param>
        /// <param name="filePath">保存的本地文件路径</param>
        /// <param name="opt">请求选项（查询参数、请求头）</param>
        /// <param name="cancellation"></param>
        /// <returns>包含下载信息的HttpResult</returns>
        Task<IHttpResult<DownloadResult>> DownloadFileAsync(string url, string filePath, HttpSendOptions? opt = null,
                                                            CancellationToken cancellation = default);
    }
}
