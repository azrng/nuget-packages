using Azrng.Core.Exceptions;
using Azrng.SettingConfig.Dto;
using Azrng.SettingConfig.Interface;
using Azrng.SettingConfig.Service;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace Azrng.SettingConfig.Test;

public sealed class ConfigServiceTests : IDisposable
{
    private readonly Mock<IDataSourceProvider> _store = new();
    private readonly Mock<IConnectInterface> _callbacks = new();
    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;
    private readonly IConfigExternalProvideService _client;
    private readonly IConfigSettingService _service;
    private string _value = "原值";

    public ConfigServiceTests()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSettingConfig(o => o.DbConnectionString = "Host=unused");
        services.AddSingleton(_store.Object);
        services.AddSingleton(_callbacks.Object);
        _provider = services.BuildServiceProvider();
        _scope = _provider.CreateScope();
        _client = _scope.ServiceProvider.GetRequiredService<IConfigExternalProvideService>();
        _service = _scope.ServiceProvider.GetRequiredService<IConfigSettingService>();
        _store.Setup(x => x.GetConfigValueAsync("k")).ReturnsAsync(() => _value);
        _store.Setup(x => x.GetConfigDetails(1)).ReturnsAsync(new GetConfigDetailsResult { Key = "k", Value = _value });
        _callbacks.Setup(x => x.ItemValidate(It.IsAny<UpdateConfigDetailsRequest>())).ReturnsAsync((true, ""));
        _callbacks.Setup(x => x.DeleteSuccessHandle("k", "原值")).ReturnsAsync((true, ""));
    }

    [Fact]
    public async Task ExternalUpdateInvalidatesCachedContent()
    {
        Assert.Equal("原值", await _client.GetConfigContentAsync("k"));
        _store.Setup(x => x.UpdateConfigValueAsync("k", "新值", null))
            .Callback(() => _value = "新值").ReturnsAsync(true);
        Assert.True(await _client.UpdateConfigContentAsync("k", "新值"));
        Assert.Equal("新值", await _client.GetConfigContentAsync("k"));
    }

    [Fact]
    public async Task SlowReaderCannotRepopulateOldContentAfterUpdate()
    {
        var pending = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        _store.SetupSequence(x => x.GetConfigValueAsync("k")).Returns(pending.Task).ReturnsAsync("新值");
        _store.Setup(x => x.UpdateConfigValueAsync("k", "新值", null)).ReturnsAsync(true);
        var read = _client.GetConfigContentAsync("k");
        Assert.True(await _client.UpdateConfigContentAsync("k", "新值"));
        pending.SetResult("原值");
        await read;
        Assert.Equal("新值", await _client.GetConfigContentAsync("k"));
    }

    [Fact]
    public async Task MissingKeyRespectsThrowError()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => _client.GetConfigContentAsync("missing"));
        await Assert.ThrowsAsync<NotFoundException>(() => _client.GetConfigAsync<int>("missing"));
        await Assert.ThrowsAsync<NotFoundException>(() => _client.GetConfigContentAsync(new[] { "k", "missing" }));
        Assert.Null(await _client.GetConfigContentAsync("missing", false));
        Assert.Equal(0, await _client.GetConfigAsync<int>("missing", false));
        Assert.Single(await _client.GetConfigContentAsync(new[] { "k", "missing" }, false));
    }

    [Fact]
    public async Task RejectedDeleteDoesNotWrite()
    {
        _callbacks.Setup(x => x.ItemValidate(It.Is<UpdateConfigDetailsRequest>(r => r.ConfigId == 1 && r.Value == "原值")))
            .ReturnsAsync((false, "禁止删除"));
        Assert.False((await _service.DeleteConfigAsync(1)).IsSuccess);
        _store.Verify(x => x.DeleteConfigAsync(1), Times.Never);
        _callbacks.Verify(x => x.DeleteSuccessHandle("k", "原值"), Times.Never);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DeleteUsesStoreResult(bool deleted)
    {
        _store.Setup(x => x.DeleteConfigAsync(1)).ReturnsAsync(deleted);
        Assert.Equal(deleted, (await _service.DeleteConfigAsync(1)).IsSuccess);
        _callbacks.Verify(x => x.DeleteSuccessHandle("k", "原值"), Times.Exactly(deleted ? 1 : 0));
    }

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
    }
}
