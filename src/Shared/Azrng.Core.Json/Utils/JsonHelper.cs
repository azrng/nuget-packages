using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.Json;

namespace Azrng.Core.Json.Utils
{
    /// <summary>独立于依赖注入配置的 JSON 工具。</summary>
    public static class JsonHelper
    {
        private static readonly DefaultJsonSerializerOptions Defaults = new();

        /// <summary>序列化对象，同一对象中出现重复键时抛出 JsonException。</summary>
        public static string Serialize(object obj, JsonSerializerOptions? serializerSettings = null)
        {
            return SerializeChecked(obj, serializerSettings ?? Defaults.JsonSerializeOptions);
        }

        [UnconditionalSuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode",
            Justification =
                "The 'JsonSerializer.IsReflectionEnabledByDefault' feature switch, which is set to false by default for trimmed .NET apps, ensures the JsonSerializer doesn't use Reflection.")]
        [UnconditionalSuppressMessage("AOT", "IL3050:RequiresDynamicCode", Justification = "See above.")]
        internal static string SerializeChecked<T>(T obj, JsonSerializerOptions options)
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(obj, options);
            // 在最终 JSON 上检查映射后的键，覆盖嵌套字典，避免再次调用对象的属性访问器。
            var reader = new Utf8JsonReader(bytes, new JsonReaderOptions { MaxDepth = options.MaxDepth });
            var names = new List<HashSet<string>>();
            int depth = 0;
            while (reader.Read())
            {
                switch (reader.TokenType)
                {
                    case JsonTokenType.StartObject:
                        if (depth == names.Count)
                            names.Add(new HashSet<string>(StringComparer.Ordinal));
                        depth++;
                        break;
                    case JsonTokenType.EndObject:
                        names[--depth].Clear();
                        break;
                    case JsonTokenType.PropertyName:
                        var name = reader.GetString() ?? throw new JsonException();
                        if (!names[depth - 1].Add(name))
                            throw new JsonException($"同一 JSON 对象出现重复的键“{name}”。");
                        break;
                }
            }

            return Encoding.UTF8.GetString(bytes);
        }

        /// <summary>
        /// 反序列化
        /// </summary>
        /// <typeparam name="T"></typeparam>
        /// <param name="json"></param>
        /// <param name="serializerSettings"></param>
        /// <returns></returns>
        [UnconditionalSuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode",
            Justification =
                "The 'JsonSerializer.IsReflectionEnabledByDefault' feature switch, which is set to false by default for trimmed .NET apps, ensures the JsonSerializer doesn't use Reflection.")]
        [UnconditionalSuppressMessage("AOT", "IL3050:RequiresDynamicCode", Justification = "See above.")]
        public static T? Deserialize<T>(string? json, JsonSerializerOptions? serializerSettings = null)
        {
            return string.IsNullOrWhiteSpace(json)
                ? default
                : JsonSerializer.Deserialize<T>(json, serializerSettings ?? Defaults.ReadOptions);
        }

        /// <summary>
        /// 深拷贝
        /// </summary>
        /// <typeparam name="T">原始类型</typeparam>
        /// <param name="obj">原对象</param>
        /// <returns></returns>
        [UnconditionalSuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode",
            Justification =
                "The 'JsonSerializer.IsReflectionEnabledByDefault' feature switch, which is set to false by default for trimmed .NET apps, ensures the JsonSerializer doesn't use Reflection.")]
        [UnconditionalSuppressMessage("AOT", "IL3050:RequiresDynamicCode", Justification = "See above.")]
        public static T? Clone<T>(T? obj) where T : class
        {
            if (obj is null)
                return null;

            var jsonString = JsonSerializer.SerializeToUtf8Bytes(obj);
            return JsonSerializer.Deserialize<T>(jsonString);
        }

        /// <summary>
        /// 校验完整 JSON 文档，不依赖反射元数据
        /// </summary>
        /// <param name="jsonString"></param>
        /// <returns></returns>
        public static bool IsJsonString(this string jsonString)
        {
            if (string.IsNullOrWhiteSpace(jsonString))
                return false;
            try
            {
                using var document = JsonDocument.Parse(jsonString);
                return true;
            }
            catch (JsonException)
            {
                return false;
            }
        }
    }
}
