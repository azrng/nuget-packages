using Azrng.SettingConfig.Dto;
using Microsoft.AspNetCore.Http;
using System.Diagnostics.CodeAnalysis;

namespace Azrng.SettingConfig
{
    public static class AspNetCoreDashboardContextExtensions
    {
        internal static string GetOperatorName(this HttpContext? context)
        {
            if (context?.Items[typeof(DashboardContext)] is string login)
                return login;

            var identity = context?.User.Identity;
            return identity?.IsAuthenticated == true ? identity.Name ?? string.Empty : string.Empty;
        }

        public static HttpContext GetHttpContext([NotNull] this DashboardContext context)
        {
            if (context == null) throw new ArgumentNullException(nameof(context));

            var aspNetCoreContext = context as AspNetCoreDashboardContext;
            if (aspNetCoreContext == null)
            {
                throw new ArgumentException($"Context argument should be of type `{nameof(AspNetCoreDashboardContext)}`!", nameof(context));
            }

            return aspNetCoreContext.HttpContext;
        }
    }
}