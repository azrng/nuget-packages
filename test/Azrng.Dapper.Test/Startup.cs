using Azrng.Dapper.Repository;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using System.Data;
using Xunit.DependencyInjection.Logging;

namespace Azrng.Dapper.Test;

public class Startup
{
    public void ConfigureServices(IServiceCollection service)
    {
        // 注入日志
        service.AddLogging(x => x.AddXunitOutput());

        var connection = Environment.GetEnvironmentVariable(PostgresFactAttribute.ConnectionVariable);
        if (!string.IsNullOrWhiteSpace(connection))
        {
            service.AddScoped<IDbConnection>(_ => new NpgsqlConnection(connection));
        }
        service.AddDapper();
    }

    public void Configure() { }
}