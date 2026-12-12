using Azrng.Core.Json.Utils;
using Microsoft.Extensions.Options;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Azrng.Core.Json
{
    /// <summary>按注入的设置读写 JSON，输出重名键时抛出 JsonException。</summary>
    public class SysTextJsonSerializer : IJsonSerializer
    {
        private readonly DefaultJsonSerializerOptions _serializerConfig;

        /// <summary>使用独立的读写设置创建序列化器。</summary>
        public SysTextJsonSerializer(IOptions<DefaultJsonSerializerOptions> serializerOptions)
        {
            _serializerConfig = serializerOptions.Value;
        }

        public string ToJson<T>(T obj) where T : class
        {
            return JsonHelper.SerializeChecked(obj, _serializerConfig.JsonSerializeOptions);
        }

        [UnconditionalSuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode",
            Justification =
                "The 'JsonSerializer.IsReflectionEnabledByDefault' feature switch, which is set to false by default for trimmed .NET apps, ensures the JsonSerializer doesn't use Reflection.")]
        [UnconditionalSuppressMessage("AOT", "IL3050:RequiresDynamicCode", Justification = "See above.")]
        public T? ToObject<T>(string json)
        {
            return string.IsNullOrWhiteSpace(json) ? default : JsonSerializer.Deserialize<T>(json, _serializerConfig.ReadOptions);
        }

        [UnconditionalSuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode",
            Justification =
                "The 'JsonSerializer.IsReflectionEnabledByDefault' feature switch, which is set to false by default for trimmed .NET apps, ensures the JsonSerializer doesn't use Reflection.")]
        [UnconditionalSuppressMessage("AOT", "IL3050:RequiresDynamicCode", Justification = "See above.")]
        public T? Clone<T>(T obj) where T : class
        {
            if (obj is null)
                return null;

            var bytes = JsonSerializer.SerializeToUtf8Bytes(obj, _serializerConfig.CloneWriteOptions);
            return JsonSerializer.Deserialize<T>(bytes, _serializerConfig.CloneReadOptions);
        }

        [UnconditionalSuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode",
            Justification =
                "The 'JsonSerializer.IsReflectionEnabledByDefault' feature switch, which is set to false by default for trimmed .NET apps, ensures the JsonSerializer doesn't use Reflection.")]
        [UnconditionalSuppressMessage("AOT", "IL3050:RequiresDynamicCode", Justification = "See above.")]
        public List<T>? ToList<T>(string json)
        {
            return string.IsNullOrWhiteSpace(json) ? null : JsonSerializer.Deserialize<List<T>>(json, _serializerConfig.ReadOptions);
        }

        /// <summary>
        /// 读取根对象中的指定属性，输入无效或缺少属性时返回 null。
        /// </summary>
        /// <returns></returns>
        public static string? GetValue(string json, string key)
        {
            if (string.IsNullOrWhiteSpace(json) || key is null)
                return null;

            try
            {
                using var doc = JsonDocument.Parse(json);
                return doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty(key, out var value)
                    ? value.ToString()
                    : null;
            }
            catch (JsonException)
            {
                return null;
            }
        }

        /// <summary>
        /// 将 JSON 解析为节点，保留根节点的实际类型。
        /// </summary>
        /// <param name="json"></param>
        /// <returns></returns>
        public static JsonNode? JsonToArrayList(string json)
        {
            var jsonNode = JsonNode.Parse(json);

            return jsonNode;
        }
    }
}
