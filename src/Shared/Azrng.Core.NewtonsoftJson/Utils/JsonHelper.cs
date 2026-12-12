using System.Globalization;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Linq;

namespace Azrng.Core.NewtonsoftJson.Utils
{
    /// <summary>
    /// Json 静态工具类
    /// </summary>
    public static class JsonHelper
    {
        /// <summary>
        /// 对象转json字符串
        /// </summary>
        /// <param name="obj"></param>
        /// <returns></returns>
        [Obsolete]
        public static string ToJson(object obj)
        {
            return Serialize(obj);
        }

        /// <summary>
        /// json字符串转对象
        /// </summary>
        /// <typeparam name="T"></typeparam>
        /// <param name="json"></param>
        /// <returns></returns>
        [Obsolete]
        public static T? ToObject<T>(string? json)
        {
            return json == null ? default : JsonConvert.DeserializeObject<T>(json);
        }

        /// <summary>
        /// 序列化对象，同一对象中出现重复键时抛出 JsonSerializationException。
        /// </summary>
        /// <param name="obj"></param>
        /// <param name="serializerSettings"></param>
        /// <returns></returns>
        public static string Serialize(object obj, JsonSerializerSettings? serializerSettings = null)
        {
            var serializer = JsonSerializer.CreateDefault(serializerSettings);
            if (serializerSettings is null)
                serializer.Converters.Insert(0, new IsoDateTimeConverter { DateTimeFormat = "yyyy-MM-dd HH:mm:ss" });

            using var output = new StringWriter(CultureInfo.InvariantCulture);
            using var writer = new UniquePropertyWriter(output);
            serializer.Serialize(writer, obj);
            return output.ToString();
        }

        /// <summary>
        /// 反序列化
        /// </summary>
        /// <typeparam name="T"></typeparam>
        /// <param name="json"></param>
        /// <param name="serializerSettings"></param>
        /// <returns></returns>
        public static T? Deserialize<T>(string? json, JsonSerializerSettings? serializerSettings = null)
        {
            return string.IsNullOrWhiteSpace(json) ? default : JsonConvert.DeserializeObject<T>(json, serializerSettings);
        }

        /// <summary>
        /// json字符串转list
        /// </summary>
        /// <typeparam name="T"></typeparam>
        /// <param name="json"></param>
        /// <returns></returns>
        public static List<T>? ToList<T>(string? json)
        {
            return json == null ? null : JsonConvert.DeserializeObject<List<T>>(json);
        }

        /// <summary>
        /// 验证json字符串是否是JArray
        /// </summary>
        /// <param name="jsonStr"></param>
        /// <returns></returns>
        public static bool IsJArrayString(string? jsonStr)
        {
            return ReadTokenType(jsonStr) == JTokenType.Array;
        }

        /// <summary>
        /// 是否是json字符串
        /// </summary>
        /// <param name="jsonStr"></param>
        /// <returns></returns>
        public static bool IsJsonString(string jsonStr)
        {
            return ReadTokenType(jsonStr).HasValue;
        }

        private static JTokenType? ReadTokenType(string? json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return null;

            try
            {
                return JToken.Parse(json).Type;
            }
            catch (JsonReaderException)
            {
                return null;
            }
        }

        // 每个对象独立检查最终写出的名称，允许不同数组元素复用相同键。
        private sealed class UniquePropertyWriter : JsonTextWriter
        {
            private readonly List<HashSet<string>> _names = new();
            private int _depth;

            public UniquePropertyWriter(TextWriter output) : base(output) { }

            public override void WriteStartObject()
            {
                base.WriteStartObject();
                if (_depth == _names.Count)
                    _names.Add(new HashSet<string>(StringComparer.Ordinal));
                _depth++;
            }

            public override void WriteEndObject()
            {
                base.WriteEndObject();
                _names[--_depth].Clear();
            }

            public override void WritePropertyName(string name) => WritePropertyName(name, true);

            public override void WritePropertyName(string name, bool escape)
            {
                if (!_names[_depth - 1].Add(name))
                    throw new JsonSerializationException($"同一 JSON 对象出现重复的键“{name}”。");

                base.WritePropertyName(name, escape);
            }
        }

        /// <summary>
        /// 深拷贝
        /// </summary>
        /// <typeparam name="T">原始类型</typeparam>
        /// <param name="obj">原对象</param>
        /// <returns></returns>
        public static T? Clone<T>(T? obj)
            where T : class
        {
            return obj == null
                ? null
                : JsonConvert.DeserializeObject<T>(JsonConvert.SerializeObject(obj));
        }
    }
}
