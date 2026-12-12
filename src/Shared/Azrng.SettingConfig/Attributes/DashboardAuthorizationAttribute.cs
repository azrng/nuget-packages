using Azrng.SettingConfig.Dto;
using Azrng.SettingConfig.Service;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Azrng.SettingConfig.Attributes;

/// <summary>
/// 页面和配置 API 共用授权判断，不依赖宿主的中间件顺序或字符串路径匹配。
/// </summary>
[AttributeUsage(AttributeTargets.Class)]
internal sealed class DashboardAuthorizationAttribute : Attribute, IAuthorizationFilter
{
    public void OnAuthorization(AuthorizationFilterContext context)
    {
        var http = context.HttpContext;
        var options = http.RequestServices.GetRequiredService<IOptions<DashboardOptions>>().Value;
        if (!Authorize(http, options))
            context.Result = new EmptyResult();
    }

    internal static bool Authorize(HttpContext http, DashboardOptions options)
    {
        var context = new AspNetCoreDashboardContext(options, http);
        var filters = options.Authorization as IDashboardAuthorizationFilter[] ?? options.Authorization?.ToArray();
        if (filters is { Length: > 0 } && filters.All(filter => filter.Authorize(context)))
            return true;

        // Basic 过滤器可能已经写入 HTTPS 跳转，自定义过滤器也可以指定 403。
        if (!http.Response.HasStarted && http.Response.StatusCode == StatusCodes.Status200OK)
            http.Response.StatusCode = StatusCodes.Status401Unauthorized;

        return false;
    }
}
