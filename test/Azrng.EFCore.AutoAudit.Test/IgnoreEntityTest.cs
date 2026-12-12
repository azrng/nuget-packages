using Azrng.EFCore.AutoAudit.Domain;
using Azrng.Core.Model;
using Azrng.EFCore.AutoAudit.Test.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Azrng.EFCore.AutoAudit.Test;

public class IgnoreEntityTest
{
    [Fact]
    public void IgnoreEntity1()
    {
        var services = new ServiceCollection();
        // 添加业务数据库
        services.AddDbContext<TestDbContext>((provider, options) =>
        {
            options.UseSqlite("Data Source=:memory:");
            options.AddInterceptors(provider.GetRequiredService<AuditInterceptor>());
        });

        // 添加审计
        services.AddEFCoreAutoAudit(builder =>
        {
            builder.IgnoreEntity<Test2Entity>()
                .WithAuditRecordsDbContextStore(options => { options.UseSqlite("Data Source=:memory:"); });
        }, DatabaseType.Sqlite);
        using var serviceProvider = services.BuildServiceProvider();

        using var scope = serviceProvider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<TestDbContext>();

        // 添加 查询  删除

        var auditDb = scope.ServiceProvider.GetRequiredService<AuditRecordsDbContext>();
        auditDb.Database.OpenConnection();
        auditDb.Database.EnsureCreated();
        context.Database.OpenConnection();
        context.Database.EnsureCreated();
        context.TestEntities.Add(new TestEntity { Name = "test1", CreatedAt = DateTimeOffset.Now });
        context.SaveChanges();

        context.Test2Entities.Add(new Test2Entity { Name = "test1", CreatedAt = DateTimeOffset.Now });
        context.SaveChanges();
        var entity = context.TestEntities.Find(1);
        if (entity is not null)
        {
            context.TestEntities.Remove(entity);
            context.SaveChanges();
        }
        var records = auditDb.AuditRecords.AsNoTracking().ToList();
        Assert.Equal(2, records.Count);
        Assert.All(records, r => Assert.Equal("test", r.TableName));
    }

    [Fact]
    public void IgnoreEntity2()
    {
        var services = new ServiceCollection();
        // 添加业务数据库
        services.AddDbContext<TestDbContext>((provider, options) =>
        {
            options.UseSqlite("Data Source=:memory:");
            options.AddInterceptors(provider.GetRequiredService<AuditInterceptor>());
        });

        // 添加审计
        services.AddEFCoreAutoAudit(builder =>
        {
            builder.IgnoreEntity(typeof(Test2Entity))
                .WithAuditRecordsDbContextStore(options => { options.UseSqlite("Data Source=:memory:"); });
        }, DatabaseType.Sqlite);
        using var serviceProvider = services.BuildServiceProvider();

        using var scope = serviceProvider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<TestDbContext>();

        // 添加 查询  删除

        var auditDb = scope.ServiceProvider.GetRequiredService<AuditRecordsDbContext>();
        auditDb.Database.OpenConnection();
        auditDb.Database.EnsureCreated();
        context.Database.OpenConnection();
        context.Database.EnsureCreated();
        context.TestEntities.Add(new TestEntity { Name = "test1", CreatedAt = DateTimeOffset.Now });
        context.SaveChanges();

        context.Test2Entities.Add(new Test2Entity { Name = "test1", CreatedAt = DateTimeOffset.Now });
        context.SaveChanges();
        var entity = context.TestEntities.Find(1);
        if (entity is not null)
        {
            context.TestEntities.Remove(entity);
            context.SaveChanges();
        }
        var records = auditDb.AuditRecords.AsNoTracking().ToList();
        Assert.Equal(2, records.Count);
        Assert.All(records, r => Assert.Equal("test", r.TableName));
    }

    [Fact]
    public void IgnoreEntity3()
    {
        var services = new ServiceCollection();
        // 添加业务数据库
        services.AddDbContext<TestDbContext>((provider, options) =>
        {
            options.UseSqlite("Data Source=:memory:");
            options.AddInterceptors(provider.GetRequiredService<AuditInterceptor>());
        });

        // 添加审计
        services.AddEFCoreAutoAudit(builder =>
        {
            builder.IgnoreTable("test2")
                .WithAuditRecordsDbContextStore(options => { options.UseSqlite("Data Source=:memory:"); });
        }, DatabaseType.Sqlite);
        using var serviceProvider = services.BuildServiceProvider();

        using var scope = serviceProvider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<TestDbContext>();

        // 添加 查询  删除

        var auditDb = scope.ServiceProvider.GetRequiredService<AuditRecordsDbContext>();
        auditDb.Database.OpenConnection();
        auditDb.Database.EnsureCreated();
        context.Database.OpenConnection();
        context.Database.EnsureCreated();
        context.TestEntities.Add(new TestEntity { Name = "test1", CreatedAt = DateTimeOffset.Now });
        context.SaveChanges();

        context.Test2Entities.Add(new Test2Entity { Name = "test1", CreatedAt = DateTimeOffset.Now });
        context.SaveChanges();
        var entity = context.TestEntities.Find(1);
        if (entity is not null)
        {
            context.TestEntities.Remove(entity);
            context.SaveChanges();
        }
        var records = auditDb.AuditRecords.AsNoTracking().ToList();
        Assert.Equal(2, records.Count);
        Assert.All(records, r => Assert.Equal("test", r.TableName));
    }
}