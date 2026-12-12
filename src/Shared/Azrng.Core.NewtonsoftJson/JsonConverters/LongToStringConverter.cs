using Newtonsoft.Json;
using System.Globalization;

namespace Azrng.Core.NewtonsoftJson.JsonConverters
{
    /// <summary>
    /// long 转字符串转换器
    /// </summary>
    public class LongToStringConverter : JsonConverter
    {
        public override object ReadJson(JsonReader reader, Type objectType, object? existingValue, JsonSerializer serializer)
        {
            if (reader.TokenType == JsonToken.Integer && reader.Value is long number)
                return number;

            if ((reader.TokenType is JsonToken.String or JsonToken.Integer) &&
                long.TryParse(Convert.ToString(reader.Value, CultureInfo.InvariantCulture),
                    NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
                return parsed;

            throw new JsonSerializationException($"路径 {reader.Path} 的值不是有效的 Int64 整数。");
        }

        public override bool CanConvert(Type objectType) => objectType == typeof(long);

        public override void WriteJson(JsonWriter writer, object? value, JsonSerializer serializer)
        {
            writer.WriteValue(((long?)value)?.ToString(CultureInfo.InvariantCulture));
        }
    }
}
