using Azrng.Core.Json.JsonConverters;
using System.Runtime.CompilerServices;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Azrng.Core.Json
{
    /// <summary>
    /// 默认json序列化配置
    /// </summary>
    public class DefaultJsonSerializerOptions
    {
        private readonly Lazy<JsonSerializerOptions> _cloneWriteOptions;
        private readonly Lazy<JsonSerializerOptions> _cloneReadOptions;
        private readonly Lazy<JsonSerializerOptions> _readOptions;

        /// <summary>创建默认选项，首次使用时按配置生成克隆和读取设置。</summary>
        public DefaultJsonSerializerOptions()
        {
            _cloneWriteOptions = new(() => ForClone(JsonSerializeOptions));
            _cloneReadOptions = new(() => ForClone(JsonDeserializeOptions));
            _readOptions = new(CreateReadOptions);
        }

        internal JsonSerializerOptions CloneWriteOptions => _cloneWriteOptions.Value;

        internal JsonSerializerOptions CloneReadOptions => _cloneReadOptions.Value;

        private static JsonSerializerOptions ForClone(JsonSerializerOptions source)
        {
            var options = new JsonSerializerOptions(source) { DictionaryKeyPolicy = null };
            // 展示格式可能截断时间精度或时区，克隆时使用框架的往返格式。
            for (int i = options.Converters.Count - 1; i >= 0; i--)
            {
                if (options.Converters[i] is DateTimeToStringConverter or DateTimeOffsetToStringConverter or JsonDateTimeConverter)
                    options.Converters.RemoveAt(i);
            }

            return options;
        }

        internal JsonSerializerOptions ReadOptions => _readOptions.Value;

        private JsonSerializerOptions CreateReadOptions()
        {
            var options = JsonDeserializeOptions;
            var fallback = JsonCompatibleConverter.DateTimeReader;
            int index = options.Converters.IndexOf(fallback);
            if (index < 0 || index == options.Converters.Count - 1)
                return options;

            // 兼容读取器只做兜底，不能抢先处理调用方追加的自定义格式。
            var copy = new JsonSerializerOptions(options);
            copy.Converters.Remove(fallback);
            copy.Converters.Add(fallback);
            return copy;
        }

        /// <summary>
        /// 获取 json 序列化选项
        /// </summary>
        public JsonSerializerOptions JsonSerializeOptions { get; set; } = CreateJsonSerializeOptions();

        /// <summary>
        /// 获取 json 反序列化选项
        /// </summary>
        public JsonSerializerOptions JsonDeserializeOptions { get; set; } = CreateJsonDeserializeOptions();

        /// <summary>
        /// 创建反序列化JsonSerializerOptions
        /// </summary>
        /// <returns></returns>
        private static JsonSerializerOptions CreateJsonDeserializeOptions()
        {
            var options = CreateJsonSerializeOptions();
            if (RuntimeFeature.IsDynamicCodeSupported)
            {
                options.Converters.Add(JsonCompatibleConverter.EnumReader);
            }

            options.Converters.Add(JsonCompatibleConverter.DateTimeReader);
            return options;
        }

        /// <summary>
        /// 创建序列化JsonSerializerOptions
        /// </summary>
        private static JsonSerializerOptions CreateJsonSerializeOptions()
        {
            return new JsonSerializerOptions
                   {
                       // 属性名不区分大小写
                       PropertyNameCaseInsensitive = true,
                       PropertyNamingPolicy = JsonNamingPolicy.CamelCase, // 启用驼峰格式
                       DictionaryKeyPolicy = JsonNamingPolicy.CamelCase, // 启用驼峰格式
                       Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // 关闭默认转义
                       ReferenceHandler = ReferenceHandler.IgnoreCycles, // 忽略循环引用
                       ReadCommentHandling = JsonCommentHandling.Skip, //跳过注释
                       AllowTrailingCommas = true, // 允许尾随逗号
                   };
        }

#if NET8_0_OR_GREATER
        /// <summary>
        /// 插入指定的<see cref="System.Text.Json.Serialization.JsonSerializerContext"/>到所有序列化选项的TypeInfoResolverChain的最前位置
        /// </summary>
        /// <param name="context"></param>
        public void PrependJsonSerializerContext(System.Text.Json.Serialization.JsonSerializerContext context)
        {
            this.JsonSerializeOptions.TypeInfoResolverChain.Insert(0, context);
            this.JsonDeserializeOptions.TypeInfoResolverChain.Insert(0, context);
        }
#endif
    }
}
