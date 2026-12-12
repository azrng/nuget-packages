using Azrng.Core.Exceptions;
using Azrng.SettingConfig.Dto;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Newtonsoft.Json;

namespace Azrng.SettingConfig.Service
{
    public class ConfigExternalProvideService : IConfigExternalProvideService
    {
        private readonly IDataSourceProvider _dataSourceProvider;
        private readonly ILogger<ConfigExternalProvideService> _logger;
        private readonly IDistributedCache _cache;
        private readonly DashboardOptions _config;

        public ConfigExternalProvideService(IDataSourceProvider dataSourceProvider,
            IOptions<DashboardOptions> options,
            ILogger<ConfigExternalProvideService> logger, IDistributedCache cache)
        {
            _dataSourceProvider = dataSourceProvider;
            _logger = logger;
            _cache = cache;
            _config = options.Value;
        }

        public async Task<string> GetConfigContentAsync(string configKey, bool throwError = true)
        {
            var key = await SettingConfigConst.GetValueKeyAsync(_cache, _config, configKey);
            var crConfigContent = await _cache.GetStringAsync(key).ConfigureAwait(false);
            if (crConfigContent != null)
                return crConfigContent;

            var crConfig = await _dataSourceProvider.GetConfigValueAsync(configKey)
                .ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(crConfig))
            {
                if (throwError)
                    throw new NotFoundException($"未找到配置项：{configKey}");
                return null;
            }

            await _cache.SetStringAsync(key, crConfig,
                    SettingConfigConst.Expiration(_config))
                .ConfigureAwait(false);
            return crConfig;
        }

        public async Task<List<GetConfigKeyAndValueDto>> GetConfigContentAsync(IEnumerable<string> configKeys,
            bool throwError = true)
        {
            var result = new List<GetConfigKeyAndValueDto>();
            foreach (var key in configKeys)
            {
                var value = await GetConfigContentAsync(key, throwError);
                if (value != null)
                {
                    result.Add(new GetConfigKeyAndValueDto(key, value));
                }
            }

            return result;
        }

        public async Task<T> GetConfigAsync<T>(string configKey, bool throwError = true)
        {
            var content = await GetConfigContentAsync(configKey, throwError).ConfigureAwait(false);
            if (content == null)
                return default;

            try
            {
                return JsonConvert.DeserializeObject<T>(content);
            }
            catch (JsonException)
            {
                // 解析异常可能包含配置原文，避免写入日志。
                _logger.LogError("配置反序列化失败，配置键 {Key}", configKey);
                if (throwError)
                    throw new ArgumentException("获取配置信息出错");

                return default;
            }
        }

        public async Task<bool> UpdateConfigContentAsync(string key, string value, string updateUserId = null)
        {
            if (!await _dataSourceProvider.UpdateConfigValueAsync(key, value, updateUserId))
                return false;

            await SettingConfigConst.InvalidateAsync(_cache, _config, key);
            return true;
        }

        public Task<bool> AddIfNotExistsAsync(List<AddSettingInfoDto> settingInfoDto)
        {
            return _dataSourceProvider.AddConfigListAsync(settingInfoDto);
        }
    }
}