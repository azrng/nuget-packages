using System.Reflection;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;

namespace Azrng.EFCore.AutoAudit.Helper;

internal static class JsonHelper
{
    /// <summary>
    /// 缓存的序列化选项实例，避免每次序列化都创建新对象
    /// </summary>
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        // 属性名不区分大小写
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, // 启用驼峰格式
        DictionaryKeyPolicy = JsonNamingPolicy.CamelCase,
        // 使用安全的编码器，防止 XSS 攻击
        // 允许常用 Unicode 字符范围，同时转义 HTML 特殊字符
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.BasicLatin, UnicodeRanges.All),
        ReferenceHandler = ReferenceHandler.IgnoreCycles, // 忽略循环引用
        TypeInfoResolver = CreateResolver()
    };

    public static string ToJson(this object obj)
    {
        return JsonSerializer.Serialize(obj, SerializerOptions);
    }

    public static T? ToObject<T>(this string json)
    {
        return JsonSerializer.Deserialize<T>(json, SerializerOptions);
    }

    // 普通标量不走序列化。复杂对象在保存时复制，防止提交前被调用者修改。
    internal static object? Snapshot(object? value)
    {
        if (value is string text) return FilterJsonText(text);
        if (value is null or decimal or DateTime or DateTimeOffset or DateOnly or TimeOnly or TimeSpan or Guid ||
            value.GetType().IsPrimitive || value.GetType().IsEnum)
            return value;
        if (value is byte[] bytes) return bytes.ToArray();

        var type = value.GetType();
        var node = JsonSerializer.SerializeToNode(value, type, SnapshotOptions);
        if (node == null) return null;
        RemoveSensitiveValues(node);
        try
        {
            return node.Deserialize(type, SnapshotOptions);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException)
        {
            // 只读类型、必填成员等无法安全还原时，只保留已过滤的 JSON。
            return JsonSerializer.SerializeToElement(node);
        }
    }

    private static readonly JsonSerializerOptions SnapshotOptions = new()
    {
        ReferenceHandler = ReferenceHandler.IgnoreCycles,
        TypeInfoResolver = CreateResolver()
    };

    private static DefaultJsonTypeInfoResolver CreateResolver()
    {
        var resolver = new DefaultJsonTypeInfoResolver();
        resolver.Modifiers.Add(info =>
        {
            foreach (var property in info.Properties)
            {
                if (AuditInterceptor.IsSensitiveProperty(property.Name) ||
                    property.AttributeProvider is MemberInfo member && AuditInterceptor.IsSensitiveProperty(member.Name))
                    property.ShouldSerialize = (_, _) => false;
            }
        });
        return resolver;
    }

    private static string FilterJsonText(string text)
    {
        var span = text.AsSpan().Trim();
        if (span.Length < 2 || span[0] is not ('{' or '[')) return text;
        try
        {
            var node = JsonNode.Parse(text);
            return node != null && RemoveSensitiveValues(node) ? node.ToJsonString() : text;
        }
        catch (JsonException)
        {
            // 普通文本也可能以括号开头，仍按原文本记录。
            return text;
        }
    }

    private static bool RemoveSensitiveValues(JsonNode node)
    {
        var changed = false;
        // 字典和 JSON 文档不经过普通 CLR 属性的元数据过滤。
        if (node is JsonObject obj)
        {
            foreach (var (key, child) in obj.ToArray())
            {
                if (AuditInterceptor.IsSensitiveProperty(key)) changed |= obj.Remove(key);
                else if (child != null) changed |= RemoveSensitiveValues(child);
            }
        }
        else if (node is JsonArray array)
        {
            foreach (var child in array)
                if (child != null) changed |= RemoveSensitiveValues(child);
        }
        return changed;
    }
}
