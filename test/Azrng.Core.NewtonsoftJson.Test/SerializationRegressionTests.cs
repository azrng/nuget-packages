using Azrng.Core.NewtonsoftJson.ContractResolvers;
using Azrng.Core.NewtonsoftJson.JsonConverters;
using Azrng.Core.NewtonsoftJson.Utils;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Newtonsoft.Json;
using Xunit;

namespace Azrng.Core.NewtonsoftJson.Test;

public class SerializationRegressionTests
{
    private static IJsonSerializer CreateSerializer() =>
        new NewtonsoftJsonSerializer(Options.Create(new JsonNetSerializerOptions()));

    [Fact]
    public void Clone_PreservesCaseSensitiveDictionaryKeys()
    {
        var data = new Dictionary<string, int> { ["Foo"] = 1, ["foo"] = 2 };
        var serializer = CreateSerializer();
        Assert.Equal(data, serializer.Clone(data));
        Assert.Throws<JsonSerializationException>(() => serializer.ToJson(data));
        Assert.Throws<JsonSerializationException>(() => serializer.ToJson(new { Items = new[] { data } }));
        var normal = new Dictionary<string, int> { ["Foo"] = 1 };
        Assert.Equal("[{\"foo\":1},{\"foo\":1}]", serializer.ToJson(new[] { normal, normal }));
        Assert.Throws<JsonSerializationException>(() => JsonHelper.Serialize(data, new JsonNetSerializerOptions().JsonSerializeOptions));
    }

    [Fact]
    public void RepeatedRegistration_ResolvesOneSerializer()
    {
        var services = new ServiceCollection();
        services.ConfigureNewtonsoftJson();
        services.ConfigureNewtonsoftJson();
        using var provider = services.BuildServiceProvider();
        Assert.Single(provider.GetServices<IJsonSerializer>());
    }

    [Fact]
    public void Clone_PreservesTimeWithoutChangingWireFormat()
    {
        var serializer = CreateSerializer();
        var offset = new DateTimeOffset(2025, 12, 3, 14, 59, 17, 678, TimeSpan.FromHours(-5)).AddTicks(7);
        var data = new Timestamp(offset, offset.UtcDateTime);
        var clone = serializer.Clone(data);
        Assert.NotNull(clone);
        Assert.True(offset.EqualsExact(clone.Offset));
        Assert.Equal(data.Utc, clone.Utc);
        Assert.Equal(DateTimeKind.Utc, clone.Utc.Kind);
        Assert.Contains("\"offset\":\"2025-12-03 14:59:17\"", serializer.ToJson(data));
    }

    [Theory]
    [InlineData("\"abc\"")]
    [InlineData("\"9223372036854775808\"")]
    [InlineData("9223372036854775808")]
    [InlineData("1.9")]
    [InlineData("true")]
    [InlineData("null")]
    public void LongConverters_RejectInvalidIds(string token)
    {
        var settings = new JsonSerializerSettings { ContractResolver = new CustomContractResolver() };
        Assert.Throws<JsonSerializationException>(() => JsonHelper.Deserialize<long>(token, settings));
        settings = new JsonSerializerSettings { Converters = { new LongToStringConverter() } };
        Assert.Throws<JsonSerializationException>(() => JsonHelper.Deserialize<long>(token, settings));
    }

    [Fact]
    public void LongConverters_KeepOtherTypesAndValidIds()
    {
        var settings = new JsonSerializerSettings { Converters = { new JsonConverterLong() } };
        Assert.Equal("{\"Id\":\"3\"}", JsonHelper.Serialize(new { Id = 3L }, settings));
        Assert.Equal(long.MaxValue, JsonHelper.Deserialize<long>("\"9223372036854775807\"", settings));
        Assert.Equal(long.MinValue, JsonHelper.Deserialize<long>("-9223372036854775808", settings));
        Assert.Null(JsonHelper.Deserialize<long?>("null", settings));
    }

    [Theory]
    [InlineData("", false, false)]
    [InlineData("   ", false, false)]
    [InlineData("[", false, false)]
    [InlineData("[] []", false, false)]
    [InlineData("\r\n[1]", true, true)]
    [InlineData("{}", true, false)]
    [InlineData("null", true, false)]
    public void Helpers_ValidateTheWholeDocument(string input, bool valid, bool array)
    {
        Assert.Equal(valid, JsonHelper.IsJsonString(input));
        Assert.Equal(array, JsonHelper.IsJArrayString(input));
    }

    private record Timestamp(DateTimeOffset Offset, DateTime Utc);
}
