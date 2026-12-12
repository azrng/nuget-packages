using Azrng.SettingConfig.Attributes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System.Text.Encodings.Web;
using System.Reflection;
using System.Text;

namespace Azrng.SettingConfig
{
    /// <summary>
    /// 配置UI控制器
    /// </summary>
    public class AspNetCoreDashboardMiddleware
    {
        private const string _embeddedFileNamespace = "Azrng.SettingConfig.wwwroot";
        private readonly StaticFileMiddleware _staticFileMiddleware;
        private readonly string _pagePath;
        private readonly DashboardOptions _dashboardOptions;
        private readonly ManifestResourceService _manifestResourceService;

        public AspNetCoreDashboardMiddleware(RequestDelegate next,
                                             IWebHostEnvironment hostingEnv,
                                             ILoggerFactory loggerFactory,
                                             IOptions<DashboardOptions> options,
                                             ManifestResourceService manifestResourceService)
        {
            _dashboardOptions = options.Value;
            _pagePath = ("/" + _dashboardOptions.RoutePrefix.Trim('/')).TrimEnd('/');
            _staticFileMiddleware = CreateStaticFileMiddleware(next, hostingEnv, loggerFactory);
            _manifestResourceService = manifestResourceService;
        }

        public async Task Invoke(HttpContext httpContext)
        {
            var httpMethod = httpContext.Request.Method;
            var path = httpContext.Request.Path.Value ?? string.Empty;

            // 如果请求方法为GET，并且路径匹配指定的RoutePrefix（带有或不带尾部斜杠），则重定向到index.html页面
            if (httpMethod == "GET" &&
                (path.Equals(_pagePath, StringComparison.OrdinalIgnoreCase) || path.Equals(_pagePath + "/", StringComparison.OrdinalIgnoreCase)))
            {
                // 保留反向代理添加的路径前缀。
                var relativeIndexUrl = string.IsNullOrEmpty(path) || path.EndsWith("/")
                    ? "index.html"
                    : $"{path.Split('/').Last()}/index.html";

                RespondWithRedirect(httpContext.Response, relativeIndexUrl);
                return;
            }

            // 如果请求方法为GET，并且路径以指定前缀和index.html结尾，则根据授权过滤器对请求进行授权
            if (httpMethod == "GET" && path.Equals(_pagePath + "/index.html", StringComparison.OrdinalIgnoreCase))
            {
                if (!DashboardAuthorizationAttribute.Authorize(httpContext, _dashboardOptions))
                    return;

                await RespondWithIndexHtml(httpContext.Response, httpContext.Request.PathBase);
                return;
            }

            await _staticFileMiddleware.Invoke(httpContext);
        }

        /// <summary>
        /// 创建一个静态文件中间件
        /// </summary>
        /// <param name="next"></param>
        /// <param name="hostingEnv"></param>
        /// <param name="loggerFactory"></param>
        /// <returns></returns>
        private StaticFileMiddleware CreateStaticFileMiddleware(
            RequestDelegate next,
            IWebHostEnvironment hostingEnv,
            ILoggerFactory loggerFactory)
        {
            //用于配置静态文件处理的选项
            var staticFileOptions = new StaticFileOptions
            {
                //根据_dashboardOptions.RoutePrefix的值来确定静态文件的请求路径
                RequestPath = _pagePath,
                //使用EmbeddedFileProvider来提供静态文件，它从指定的程序集（typeof(DashboardOptions).GetTypeInfo().Assembly）和命名空间（_embeddedFileNamespace）中获取静态文件
                FileProvider = new EmbeddedFileProvider(typeof(DashboardOptions).GetTypeInfo().Assembly,
                    _embeddedFileNamespace),
            };

            return new StaticFileMiddleware(next, hostingEnv, Options.Create(staticFileOptions), loggerFactory);
        }

        /// <summary>
        /// 响应跳转
        /// </summary>
        /// <param name="response"></param>
        /// <param name="location"></param>
        private void RespondWithRedirect(HttpResponse response, string location)
        {
            response.StatusCode = 301;
            response.Headers["Location"] = location;
        }

        /// <summary>
        /// 响应Html内容
        /// </summary>
        /// <param name="response"></param>
        private async Task RespondWithIndexHtml(HttpResponse response, PathString pathBase)
        {
            response.StatusCode = 200;
            response.ContentType = "text/html;charset=utf-8";

            // 添加安全头
            AddSecurityHeaders(response);

            // 获取或者设置用于检索setting-ui页面的stream函数
            var bytes = await _manifestResourceService.GetManifestResource();
            // 按 HTML 和脚本上下文分别编码占位符。
            var htmlBuilder = new StringBuilder(Encoding.UTF8.GetString(bytes));
            foreach (var entry in GetIndexArguments(pathBase))
            {
                htmlBuilder.Replace(entry.Key, entry.Value);
            }

            await response.WriteAsync(htmlBuilder.ToString(), Encoding.UTF8);
        }

        /// <summary>
        /// 添加基础安全头
        /// </summary>
        /// <param name="response"></param>
        private void AddSecurityHeaders(HttpResponse response)
        {
            // Content-Security-Policy - 简化配置，仅保留基础防护
            response.Headers["Content-Security-Policy"] =
                "default-src 'self'; " +
                "script-src 'self' 'unsafe-inline'; " +
                "style-src 'self' 'unsafe-inline'; " +
                "img-src 'self' data:; " +
                "connect-src 'self' ws: wss:;";

            // X-Content-Type-Options - 防止 MIME 类型嗅探
            response.Headers["X-Content-Type-Options"] = "nosniff";

            // X-Frame-Options - 防止点击劫持
            response.Headers["X-Frame-Options"] = "SAMEORIGIN";
        }

        private IDictionary<string, string> GetIndexArguments(PathString pathBase)
        {
            return new Dictionary<string, string>()
            {
                { "%(PageTitle)%", HtmlEncoder.Default.Encode(_dashboardOptions.PageTitle) },
                { "%(PageDescription)%", HtmlEncoder.Default.Encode(_dashboardOptions.PageDescription) },
                { "%(BaseUrl)%", JavaScriptEncoder.Default.Encode(
                    pathBase + "/" + _dashboardOptions.ApiRoutePrefix.Trim('/')) },
            };
        }
    }
}
