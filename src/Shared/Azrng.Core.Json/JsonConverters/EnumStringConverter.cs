using System.Text.Json;
using System.Text.Json.Serialization;

namespace Azrng.Core.Json.JsonConverters
{
    /// <summary>
    /// 枚举转字符串
    /// </summary>
    /// <typeparam name="TEnum"></typeparam>
    public class EnumStringConverter<TEnum> : JsonConverter<TEnum>
    {
        private readonly bool _isNullable;

        /// <summary>创建当前枚举类型的转换器，指定能否读取空值。</summary>
        public EnumStringConverter(bool isNullType)
        {
            _isNullable = isNullType;
        }

        /// <summary>
        /// 判断当前类型是否可以使用该转换器转换
        /// </summary>
        /// <param name="objectType"></param>
        /// <returns></returns>
        public override bool CanConvert(Type objectType) => objectType == typeof(TEnum) && EnumStringConverterFactory.IsEnum(objectType);

        public override TEnum? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.Null && _isNullable)
                return default;

            var sourceType = Nullable.GetUnderlyingType(typeof(TEnum)) ?? typeof(TEnum);
            if (reader.TokenType == JsonTokenType.String &&
                Enum.TryParse(sourceType, reader.GetString(), out var result) && result is TEnum parsed)
                return parsed;

            throw new JsonException($"无法读取 {sourceType.Name} 枚举值。");
        }

        /// <summary>
        /// 值 => JSON
        /// </summary>
        /// <param name="writer"></param>
        /// <param name="value"></param>
        /// <param name="options"></param>
        public override void Write(Utf8JsonWriter writer, TEnum? value, JsonSerializerOptions options)
        {
            // 未命名值用数字字符串，组合标记用逗号分隔的名称，两者均可由 Enum.TryParse 还原。
            writer.WriteStringValue(value?.ToString());
        }
    }

    /// <summary>为枚举及其可空类型创建字符串转换器。</summary>
    public class EnumStringConverterFactory : JsonConverterFactory
    {
        /// <summary>判断是否为枚举或可空枚举。</summary>
        public static bool IsEnum(Type objectType)
        {
            if (objectType.IsEnum) return true;

            var sourceType = Nullable.GetUnderlyingType(objectType);
            return sourceType is not null && sourceType.IsEnum;
        }

        /// <summary>获取原始枚举类型或可空类型的基础类型。</summary>
        public static Type? GetSourceType(Type typeToConvert)
        {
            if (typeToConvert.IsEnum) return typeToConvert;
            return Nullable.GetUnderlyingType(typeToConvert);
        }

        // 判断该类型是否属于枚举
        public override bool CanConvert(Type typeToConvert) => IsEnum(typeToConvert);

        // 为该字段创建一个对应的类型转换器
        public override JsonConverter? CreateConverter(Type typeToConvert, JsonSerializerOptions options)
        {
            var sourceType = GetSourceType(typeToConvert);
            var converter = typeof(EnumStringConverter<>).MakeGenericType(typeToConvert);
            return (JsonConverter?)Activator.CreateInstance(converter, new object[]
                                                                      {
                                                                          sourceType != typeToConvert
                                                                      });
        }
    }
}
