using Azrng.Core.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;
using Microsoft.EntityFrameworkCore.Metadata.Conventions.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Collections.Generic;

namespace Azrng.EFCore;

/// <summary>
/// 将映射配置随 DbContextOptions 传递给模型构建过程，避免读取其他上下文的注册状态。
/// </summary>
internal sealed record ModelOptions(DatabaseType DbType, bool UseOldUpdateColumn, string Schema, Type RepositoryType)
    : IDbContextOptionsExtension, IConventionSetPlugin, IModelInitializedConvention, IModelFinalizingConvention
{
    private const string Annotation = "Azrng:ModelOptions";

    internal static void Configure(DbContextOptionsBuilder builder, DatabaseType type, bool oldColumns,
                                   string schema, Type repositoryType)
    {
        var options = new ModelOptions(type, oldColumns, type == DatabaseType.PostgresSql ? schema : null, repositoryType);
        ((IDbContextOptionsBuilderInfrastructure)builder).AddOrUpdateExtension(options);
    }

    internal static ModelOptions For(IMutableModel model) =>
        model[Annotation] as ModelOptions ?? EfCoreGlobalConfig.Defaults;

    public DbContextOptionsExtensionInfo Info => new ExtensionInfo(this);

    public void ApplyServices(IServiceCollection services) => services.AddScoped<IConventionSetPlugin>(_ => this);

    public void Validate(IDbContextOptions options) { }

    public ConventionSet ModifyConventions(ConventionSet conventions)
    {
        conventions.ModelInitializedConventions.Add(this);
        conventions.ModelFinalizingConventions.Add(this);
        return conventions;
    }

    public void ProcessModelInitialized(IConventionModelBuilder builder, IConventionContext<IConventionModelBuilder> context)
        => builder.HasAnnotation(Annotation, this);

    public void ProcessModelFinalizing(IConventionModelBuilder builder, IConventionContext<IConventionModelBuilder> context)
    {
        // 临时配置无需进入迁移快照。
        builder.HasNoAnnotation(Annotation);
    }

    // 即使上下文类型相同，不同映射配置也不能共用同一缓存模型。
    private sealed class ExtensionInfo : DbContextOptionsExtensionInfo
    {
        public ExtensionInfo(ModelOptions options) : base(options) { }
        public override bool IsDatabaseProvider => false;
        public override string LogFragment => string.Empty;
        public override int GetServiceProviderHashCode() => Extension.GetHashCode();
        public override bool ShouldUseSameServiceProvider(DbContextOptionsExtensionInfo other)
            => other is ExtensionInfo && Extension.Equals(other.Extension);
        public override void PopulateDebugInfo(IDictionary<string, string> debugInfo)
            => debugInfo[Annotation] = GetServiceProviderHashCode().ToString();
    }
}
