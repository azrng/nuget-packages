using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Azrng.Core.Json.JsonConverters
{
    /// <summary>
    /// 表示指定时期时间格式的Json转换器
    /// 支持DateTime和DateTimeOffset
    /// </summary>
    public class JsonDateTimeConverter : JsonConverterFactory
    {
        /// <summary>
        /// 获取日期时间格式
        /// </summary>
        public string DateTimeFormat { get; }

        /// <summary>
        /// 指定时期时间格式的Json转换器
        /// </summary>
        /// <exception cref="ArgumentNullException"></exception>
        /// <param name="dateTimeFormat">日期时间格式</param>
        public JsonDateTimeConverter(string dateTimeFormat)
        {
            this.DateTimeFormat = dateTimeFormat ?? throw new ArgumentNullException(nameof(dateTimeFormat));
        }

        /// <summary>
        /// 是否能转换
        /// </summary>
        /// <param name="typeToConvert"></param>
        /// <returns></returns>
        public override bool CanConvert(Type typeToConvert)
        {
            return typeToConvert == typeof(DateTime) ||
                typeToConvert == typeof(DateTime?) ||
                typeToConvert == typeof(DateTimeOffset) ||
                typeToConvert == typeof(DateTimeOffset?);
        }

        /// <summary>
        /// 创建转换器
        /// </summary>
        /// <param name="typeToConvert"></param>
        /// <param name="options"></param>
        /// <returns></returns>
        public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options)
        {
            if (typeToConvert == typeof(DateTime))
            {
                return new DateTimeConverter(this.DateTimeFormat);
            }

            if (typeToConvert == typeof(DateTime?))
            {
                return new NullableDateTimeConverter(this.DateTimeFormat);
            }

            if (typeToConvert == typeof(DateTimeOffset))
            {
                return new DateTimeOffsetConverter(this.DateTimeFormat);
            }

            return new NullableDateTimeOffsetConverter(this.DateTimeFormat);
        }

        private static DateTime? ReadDateTime(ref Utf8JsonReader reader, string format)
        {
            if (reader.TokenType != JsonTokenType.String)
                throw new JsonException("期望 DateTime 字符串。");

            if (format == "O" && reader.TryGetDateTime(out var iso))
                return iso;

            var text = reader.GetString();
            if (string.IsNullOrEmpty(text))
                return null;

            if (DateTime.TryParseExact(text, format, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var value) ||
                reader.TryGetDateTime(out value) || DateTime.TryParse(text, out value))
                return value;

            throw new JsonException("无法将字符串转换为 DateTime。");
        }

        private static DateTimeOffset? ReadDateTimeOffset(ref Utf8JsonReader reader, string format)
        {
            if (reader.TokenType != JsonTokenType.String)
                throw new JsonException("期望 DateTimeOffset 字符串。");

            if (format == "O" && reader.TryGetDateTimeOffset(out var iso))
                return iso;

            var text = reader.GetString();
            if (string.IsNullOrEmpty(text))
                return null;

            if (DateTimeOffset.TryParseExact(text, format, CultureInfo.InvariantCulture, DateTimeStyles.None, out var value) ||
                reader.TryGetDateTimeOffset(out value) || DateTimeOffset.TryParse(text, out value))
                return value;

            throw new JsonException("无法将字符串转换为 DateTimeOffset。");
        }

        /// <summary>
        /// DateTime转换器
        /// </summary>
        private class DateTimeConverter : JsonConverter<DateTime>
        {
            private readonly string format;

            public DateTimeConverter(string format)
            {
                this.format = format;
            }

            public override DateTime Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
            {
                return ReadDateTime(ref reader, format) ?? throw new JsonException("无法将空值转为 DateTime。");
            }

            public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options)
            {
                var dateTimeString = value.ToString(this.format, CultureInfo.InvariantCulture);
                writer.WriteStringValue(dateTimeString);
            }
        }


        /// <summary>
        /// DateTime?转换器
        /// </summary>
        private class NullableDateTimeConverter : JsonConverter<DateTime?>
        {
            private readonly string format;

            public NullableDateTimeConverter(string format)
            {
                this.format = format;
            }

            public override DateTime? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
            {
                return ReadDateTime(ref reader, format);
            }

            public override void Write(Utf8JsonWriter writer, DateTime? value, JsonSerializerOptions options)
            {
                if (value == null)
                {
                    writer.WriteNullValue();
                }
                else
                {
                    var dateTimeString = value.Value.ToString(this.format, CultureInfo.InvariantCulture);
                    writer.WriteStringValue(dateTimeString);
                }
            }
        }

        /// <summary>
        /// DateTimeOffset转换器
        /// </summary>
        private class DateTimeOffsetConverter : JsonConverter<DateTimeOffset>
        {
            private readonly string format;

            public DateTimeOffsetConverter(string format)
            {
                this.format = format;
            }

            public override DateTimeOffset Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
            {
                return ReadDateTimeOffset(ref reader, format) ?? throw new JsonException("无法将空值转为 DateTimeOffset。");
            }

            public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options)
            {
                var dateTimeString = value.ToString(this.format, CultureInfo.InvariantCulture);
                writer.WriteStringValue(dateTimeString);
            }
        }


        /// <summary>
        /// DateTimeOffset?转换器
        /// </summary>
        private class NullableDateTimeOffsetConverter : JsonConverter<DateTimeOffset?>
        {
            private readonly string format;

            public NullableDateTimeOffsetConverter(string format)
            {
                this.format = format;
            }

            public override DateTimeOffset? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
            {
                return ReadDateTimeOffset(ref reader, format);
            }

            public override void Write(Utf8JsonWriter writer, DateTimeOffset? value, JsonSerializerOptions options)
            {
                if (value == null)
                {
                    writer.WriteNullValue();
                }
                else
                {
                    var dateTimeString = value.Value.ToString(this.format, CultureInfo.InvariantCulture);
                    writer.WriteStringValue(dateTimeString);
                }
            }
        }
    }
}
