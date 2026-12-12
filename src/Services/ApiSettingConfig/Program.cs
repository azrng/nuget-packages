using Azrng.SettingConfig;
using Azrng.SettingConfig.BasicAuthorization;
using Microsoft.AspNetCore.Authentication;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddEndpointsApiExplorer();

builder.Services.AddSwaggerGen()
       .AddMvcResultPackFilter("/api/configDashboard");

var conn = builder.Configuration.GetConnectionString("pgsql");
var adminPassword = builder.Configuration["SettingConfig:AdminPassword"];
builder.Services.AddSettingConfig(options =>
{
    options.DbConnectionString = conn;
    options.DbSchema = "sample";
    options.RoutePrefix = "config";
    options.ApiRoutePrefix = "/api/configDashboard";
    options.PageTitle = "配置";
    // 未配置密码时保留默认本地访问策略。
    if (!string.IsNullOrWhiteSpace(adminPassword))
    {
        options.Authorization = new[]
        {
            new BasicAuthAuthorizationFilter(new BasicAuthAuthorizationFilterOptions
            {
                Users = new[] { new BasicAuthAuthorizationUser { Login = "admin", PasswordClear = adminPassword } }
            })
        };
    }
});

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// 配置 Dashboard 中间件
app.UseSettingDashboard();

app.MapControllers();
app.Run();