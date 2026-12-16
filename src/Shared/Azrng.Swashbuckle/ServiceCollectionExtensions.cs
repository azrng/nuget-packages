using Microsoft.Extensions.DependencyInjection;
#if NET10_0_OR_GREATER
using Microsoft.OpenApi;
#else
using Microsoft.OpenApi.Models;
#endif
using Swashbuckle.AspNetCore.SwaggerGen;

namespace Azrng.Swashbuckle
{
    public static class ServiceCollectionExtensions
    {
        /// <summary>
        /// 添加默认swagger配置（按标题创建 v1 文档）
        /// </summary>
        /// <param name="services"></param>
        /// <param name="action">自定义 SwaggerGenOptions 配置委托</param>
        /// <param name="title">API 标题，为空时使用 SwaggerAPI</param>
        /// <param name="showJwtToken">是否显示jwtToken</param>
        /// <returns></returns>
        /// <remarks>内部转调 <see cref="AddDefaultSwaggerGen(IServiceCollection,OpenApiInfo,Action{SwaggerGenOptions},bool)"/>；
        /// 想显示控制器等注释到swagger，要生成项目文档</remarks>
        public static IServiceCollection AddDefaultSwaggerGen(this IServiceCollection services,
                                                              Action<SwaggerGenOptions>? action = null, string? title = null,
                                                              bool showJwtToken = false)
        {
            services.AddDefaultSwaggerGen(new OpenApiInfo { Title = title ?? "SwaggerAPI", Version = "v1" }, action, showJwtToken);
            return services;
        }

        /// <summary>
        /// 添加默认swagger配置
        /// </summary>
        /// <param name="services"></param>
        /// <param name="apiInfo">文档标题、版本等 OpenAPI 信息</param>
        /// <param name="action">自定义 SwaggerGenOptions 配置委托，在默认配置之后执行</param>
        /// <param name="showJwtToken">是否显示jwtToken</param>
        /// <returns></returns>
        /// <remarks>如果想显示控制器等注释到swagger，要生成项目文档</remarks>
        public static IServiceCollection AddDefaultSwaggerGen(this IServiceCollection services, OpenApiInfo apiInfo,
                                                              Action<SwaggerGenOptions>? action = null, bool showJwtToken = false)
        {
            services.AddSwaggerGen(c =>
            {
                c.SwaggerDoc("v1", apiInfo);

                // action 排序
                c.OrderActionsBy(o => o.RelativePath);

                // 添加文件上传操作过滤器，支持 IFormFile 参数
                //c.OperationFilter<FileUploadOperationFilter>();

                //设置文档描述
                Directory.GetFiles(AppDomain.CurrentDomain.BaseDirectory, "*.xml")
                         .ToList()
                         .ForEach(file => c.IncludeXmlComments(file));

                if (showJwtToken)
                {
#if NET10_0_OR_GREATER
                    var security = new OpenApiSecurityScheme
                                   {
                                       Name = "Authorization", //jwt默认的参数名称
                                       Description = "JWT授权(数据将在请求头中进行传输) 在下方输入Bearer {token} 即可，注意两者之间有空格",
                                       In = ParameterLocation.Header, //jwt默认存放Authorization信息的位置(请求头中)
                                       Type = SecuritySchemeType.ApiKey,
                                       BearerFormat = "JWT"
                                   };
                    c.AddSecurityDefinition("Bearer", security);
                    c.AddSecurityRequirement(document => new OpenApiSecurityRequirement
                                                         {
                                                             [new OpenApiSecuritySchemeReference("Bearer", document)] = []
                                                         });
#else
                      var security = new OpenApiSecurityScheme
                                   {
                                       Name = "Authorization", //jwt默认的参数名称
                                       Description = "JWT授权(数据将在请求头中进行传输) 在下方输入Bearer {token} 即可，注意两者之间有空格",
                                       In = ParameterLocation.Header, //jwt默认存放Authorization信息的位置(请求头中)
                                       Type = SecuritySchemeType.ApiKey,
                                       Reference = new OpenApiReference { Id = "Bearer", Type = ReferenceType.SecurityScheme }
                                   };
                    c.AddSecurityDefinition("Bearer", security);
                    c.AddSecurityRequirement(new OpenApiSecurityRequirement { { security, Array.Empty<string>() } });
#endif
                }

                // 对swaggerDoc做一些特殊的处理
                action?.Invoke(c);
            });

            return services;
        }
    }
}