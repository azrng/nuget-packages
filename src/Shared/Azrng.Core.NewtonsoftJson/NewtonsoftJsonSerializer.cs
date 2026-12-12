using Azrng.Core.NewtonsoftJson.Utils;
using Microsoft.Extensions.Options;
using Newtonsoft.Json;

namespace Azrng.Core.NewtonsoftJson
{
    /// <summary>按注入的设置读写 JSON，输出重名键时抛出 JsonSerializationException。</summary>
    public class NewtonsoftJsonSerializer : IJsonSerializer
    {
        private readonly JsonNetSerializerOptions _serializerOptions;

        /// <summary>使用独立的读写设置创建序列化器。</summary>
        public NewtonsoftJsonSerializer(IOptions<JsonNetSerializerOptions> serializerOptions)
        {
            _serializerOptions = serializerOptions.Value;
        }

        public string ToJson<T>(T obj) where T : class
        {
            return JsonHelper.Serialize(obj, _serializerOptions.JsonSerializeOptions);
        }

        public T? ToObject<T>(string json)
        {
            return string.IsNullOrWhiteSpace(json) ? default : JsonConvert.DeserializeObject<T>(json, _serializerOptions.JsonDeserializeOptions);
        }

        public T? Clone<T>(T obj) where T : class
        {
            if (obj is null)
                return null;

            // 克隆不应套用对外的字典键转换和秒级展示格式。
            var write = JsonNetSerializerOptions.ForClone(_serializerOptions.JsonSerializeOptions);
            var read = JsonNetSerializerOptions.ForClone(_serializerOptions.JsonDeserializeOptions);
            return JsonConvert.DeserializeObject<T>(JsonConvert.SerializeObject(obj, write), read);
        }

        public List<T>? ToList<T>(string json)
        {
            return string.IsNullOrWhiteSpace(json)
                ? null
                : JsonConvert.DeserializeObject<List<T>>(json, _serializerOptions.JsonDeserializeOptions);
        }
    }
}
