using Newtonsoft.Json;

namespace Azrng.Core.NewtonsoftJson.ContractResolvers
{
    /// <summary>
    /// Long类型Json序列化重写
    /// 在js中传输会导致精度丢失，故而在序列化时转换成字符类型
    /// </summary>
    public class JsonConverterLong : JsonConverter
    {
        private static readonly JsonConverters.LongToStringConverter Converter = new();

        public override bool CanConvert(Type objectType) => objectType == typeof(long) || objectType == typeof(long?);

        public override object? ReadJson(JsonReader reader, Type objectType, object? existingValue, JsonSerializer serializer)
        {
            if (reader.TokenType == JsonToken.Null && objectType == typeof(long?))
                return null;

            return Converter.ReadJson(reader, objectType, existingValue, serializer);
        }

        public override void WriteJson(JsonWriter writer, object? value, JsonSerializer serializer)
            => Converter.WriteJson(writer, value, serializer);
    }
}
