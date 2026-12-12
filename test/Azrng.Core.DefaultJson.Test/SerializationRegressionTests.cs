using System.Text.Json;
using Azrng.Core.Json;
using Azrng.Core.Json.JsonConverters;
using Azrng.Core.Json.Utils;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace Azrng.Core.DefaultJson.Test;

public class SerializationRegressionTests
{
    private static IJsonSerializer CreateSerializer() =>
        new SysTextJsonSerializer(Options.Create(new DefaultJsonSerializerOptions()));

    [Fact]
    public void Clone_PreservesCaseSensitiveDictionaryKeys()
    {
        var data = new Dictionary<string, int> { ["Foo"] = 1, ["foo"] = 2 };
        var serializer = CreateSerializer();
        Assert.Equal(data, serializer.Clone(data));
        Assert.Throws<JsonException>(() => serializer.ToJson(data));
        Assert.Throws<JsonException>(() => serializer.ToJson(new { Items = new[] { data } }));
        var normal = new Dictionary<string, int> { ["Foo"] = 1 };
        Assert.Equal("[{\"foo\":1},{\"foo\":1}]", serializer.ToJson(new[] { normal, normal }));
        Assert.Throws<JsonException>(() => JsonHelper.Serialize(data));
    }

    [Fact]
    public void RepeatedRegistration_ResolvesOneSerializer()
    {
        var services = new ServiceCollection();
        services.ConfigureDefaultJson();
        services.ConfigureDefaultJson();
        using var provider = services.BuildServiceProvider();
        Assert.Single(provider.GetServices<IJsonSerializer>());
    }

    [Fact]
    public void NullableFactory_OnlyHandlesNullableStructs()
    {
        var options = new JsonSerializerOptions { Converters = { new NullableStructConverterFactory() } };
        var data = new Data(true, 34);
        var json = JsonHelper.Serialize(data, options);
        Assert.Equal(data, JsonHelper.Deserialize<Data>(json, options));
        Assert.Null(JsonHelper.Deserialize<int?>("\"   \"", options));
        Assert.Null(JsonHelper.Deserialize<int?>("null", options));
        var numbers = new JsonSerializerOptions(options) { NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowReadingFromString };
        Assert.Equal(5, JsonHelper.Deserialize<int?>("\"5\"", numbers));
        Assert.Equal("[null]", JsonHelper.Serialize(new int?[] { null }, options));
    }

    [Fact]
    public void EnumFactory_RoundTripsCompositeAndUnnamedValues()
    {
        var options = new JsonSerializerOptions { Converters = { new EnumStringConverterFactory() } };
        Permission?[] flags = { Permission.Read | Permission.Write, (Permission)8, null };
        var json = JsonHelper.Serialize(flags, options);
        Assert.Equal(flags, JsonHelper.Deserialize<Permission?[]>(json, options));
        Assert.Throws<JsonException>(() => JsonHelper.Deserialize<Permission>("\"invalid\"", options));
    }

    [Fact]
    public void TypedEnumConverter_OnlyHandlesItsOwnType()
    {
        var options = new JsonSerializerOptions { Converters = { new EnumStringConverter<Permission>(false) } };
        Assert.Equal("1", JsonHelper.Serialize(DayOfWeek.Monday, options));
    }

    [Fact]
    public void DateFactory_RoundTripsCustomPattern()
    {
        var options = new JsonSerializerOptions { Converters = { new JsonDateTimeConverter("yyyyMMddHHmmsszzz") } };
        var stamp = new DateTimeOffset(2025, 12, 3, 14, 59, 17, TimeSpan.FromHours(-5));
        var json = JsonHelper.Serialize(stamp, options);
        Assert.True(stamp.EqualsExact(JsonHelper.Deserialize<DateTimeOffset>(json, options)));
        var nullable = JsonHelper.Deserialize<DateTimeOffset?>(json, options);
        Assert.NotNull(nullable);
        Assert.True(stamp.EqualsExact(nullable.Value));
        var dateOptions = new JsonSerializerOptions { Converters = { new JsonDateTimeConverter("yyyyMMdd") } };
        Assert.Equal(stamp.Date, JsonHelper.Deserialize<DateTime>("\"20251203\"", dateOptions));
        Assert.Equal(stamp.Date, JsonHelper.Deserialize<DateTime?>("\"20251203\"", dateOptions));
        Assert.Null(JsonHelper.Deserialize<DateTime?>("\"\"", dateOptions));
    }

    [Fact]
    public void CustomDateReader_TakesPrecedenceOverFallback()
    {
        var services = new ServiceCollection();
        services.ConfigureDefaultJson(options =>
        {
            options.JsonSerializeOptions.Converters.Add(new DateTimeToStringConverter("yyyyMMdd"));
            options.JsonDeserializeOptions.Converters.Add(new DateTimeToStringConverter("yyyyMMdd"));
        });
        using var provider = services.BuildServiceProvider();
        var serializer = provider.GetRequiredService<IJsonSerializer>();
        var dates = new[] { new DateTime(2025, 12, 3) };
        Assert.Equal(dates, serializer.ToObject<DateTime[]>(serializer.ToJson(dates)));
        Assert.Equal(dates, serializer.Clone(dates));
    }

    [Fact]
    public void Clone_PreservesOffsetEvenWithDisplayConverter()
    {
        var options = new DefaultJsonSerializerOptions();
        options.JsonSerializeOptions.Converters.Add(new DateTimeOffsetToStringConverter());
        options.JsonDeserializeOptions.Converters.Add(new DateTimeOffsetToStringConverter());
        var serializer = new SysTextJsonSerializer(Options.Create(options));
        var dates = new[] { new DateTimeOffset(2025, 12, 3, 14, 59, 17, 678, TimeSpan.FromHours(-5)) };
        var clone = serializer.Clone(dates);
        Assert.NotNull(clone);
        Assert.True(dates[0].EqualsExact(clone[0]));
        Assert.Equal("[\"2025-12-03 14:59:17\"]", serializer.ToJson(dates));
    }

    [Fact]
    public void Helpers_ValidateSyntaxAndHandleMissingKeys()
    {
        Assert.True("{}".IsJsonString());
        Assert.False("[".IsJsonString());
        Assert.False(" ".IsJsonString());
        Assert.Null(SysTextJsonSerializer.GetValue("[]", "id"));
        Assert.Null(SysTextJsonSerializer.GetValue("{", "id"));
        Assert.Null(SysTextJsonSerializer.GetValue("{}", "id"));
        Assert.Equal("1", SysTextJsonSerializer.GetValue("{\"id\":1}", "id"));
    }

    private record Data(bool HasValue, int? Count);

    [Flags]
    private enum Permission { Read = 1, Write = 2 }
}
