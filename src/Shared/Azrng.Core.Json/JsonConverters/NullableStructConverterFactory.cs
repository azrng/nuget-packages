using System.Text.Json;
using System.Text.Json.Serialization;
#if NET7_0_OR_GREATER
using System.Text.Json.Serialization.Metadata;
#endif

namespace Azrng.Core.Json.JsonConverters
{
    /// <summary>
    /// null值转换工厂
    /// </summary>
    public class NullableStructConverterFactory : JsonConverterFactory
    {
        public override bool CanConvert(Type typeToConvert) => Nullable.GetUnderlyingType(typeToConvert) is not null;

        public override JsonConverter CreateConverter(Type typeToConvert,
                                                      JsonSerializerOptions options)
        {
            var underlying = Nullable.GetUnderlyingType(typeToConvert)
                ?? throw new ArgumentException("只支持可空值类型。", nameof(typeToConvert));
            var converterType = typeof(NullableConverter<>).MakeGenericType(underlying);
            return Activator.CreateInstance(converterType) as JsonConverter
                ?? throw new InvalidOperationException("无法创建可空类型转换器。");
        }

        private class NullableConverter<T> : JsonConverter<T?> where T : struct
        {
            public override T? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
            {
                if (reader.TokenType == JsonTokenType.Null ||
                    (reader.TokenType == JsonTokenType.String && string.IsNullOrWhiteSpace(reader.GetString())))
                    return null;

#if NET7_0_OR_GREATER
                return JsonSerializer.Deserialize(ref reader, (JsonTypeInfo<T>)options.GetTypeInfo(typeof(T)));
#else
                return JsonSerializer.Deserialize<T>(ref reader, options);
#endif
            }

            public override void Write(Utf8JsonWriter writer, T? value, JsonSerializerOptions options)
            {
                if (!value.HasValue)
                {
                    writer.WriteNullValue();
                    return;
                }

                // 只写基础类型，避免再次进入可空类型工厂，并保留数值处理等选项。
#if NET7_0_OR_GREATER
                JsonSerializer.Serialize(writer, value.Value, (JsonTypeInfo<T>)options.GetTypeInfo(typeof(T)));
#else
                JsonSerializer.Serialize(writer, value.Value, options);
#endif
            }
        }
    }
}
