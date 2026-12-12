## Azrng.Core.Json

这是一个基于 System.Text.Json 封装的 JSON 序列化库，提供了常用的 JSON 序列化和反序列化功能，并内置了一些常用的转换器。

### 功能特性

- 支持多框架：.NET 6.0 / 7.0 / 8.0 / 9.0 / 10.0
- 内置常用 JSON 转换器（如 LongToStringConverter、DateTime 转换器等）
- 支持自定义序列化配置
- 支持处理不规范的 JSON 格式（如包含注释、尾随逗号等）
- 提供对象深拷贝功能
- 支持通过源生成上下文在禁用反射的环境中使用

### 安装

通过 NuGet 安装:

```
Install-Package Azrng.Core.Json -Version 1.3.2
```

或通过 .NET CLI:

```
dotnet add package Azrng.Core.Json --version 1.3.2
```

### 使用方法

#### 基本配置

在 `Program.cs` 或 `Startup.cs` 中注册服务：

```c#
// 以下两种注册方式任选一种
services.ConfigureDefaultJson();

// 自定义配置
services.ConfigureDefaultJson(options =>
{
    // 自定义序列化选项
    options.JsonSerializeOptions.WriteIndented = true;
    options.JsonDeserializeOptions.PropertyNameCaseInsensitive = false;
});
```

#### 在服务中使用

注入`IJsonSerializer`接口并在代码中使用：

```c#
public class MyService
{
    private readonly IJsonSerializer _jsonSerializer;

    public MyService(IJsonSerializer jsonSerializer)
    {
        _jsonSerializer = jsonSerializer;
    }

    public void DoSomething()
    {
        var obj = new MyObject { Name = "test" };

        // 序列化对象
        string json = _jsonSerializer.ToJson(obj);

        // 反序列化对象
        var deserializedObj = _jsonSerializer.ToObject<MyObject>(json);

        // 对象深拷贝
        var clonedObj = _jsonSerializer.Clone(obj);

        // 反序列化为列表
        var list = _jsonSerializer.ToList<MyObject>("[{\"Name\":\"item1\"},{\"Name\":\"item2\"}]");
    }
}
```

#### 静态工具方法

除了通过依赖注入使用外，还提供了一个静态帮助类用于对象深拷贝：

```c#
using Azrng.Core.Json.Utils;

var obj = new MyObject { Name = "test" };
var clonedObj = JsonHelper.Clone(obj);
```

#### 内置转换器

该库包含以下内置转换器：

- `LongToStringConverter` - 长整型与字符串互转
- `DateTimeToStringConverter` - DateTime 类型处理
- `DateTimeOffsetToStringConverter` - DateTimeOffset 类型处理
- `EnumStringConverterFactory` - 枚举与字符串互转
- `NullableStringConverter` - 可空字符串处理
- `NullableStructConverterFactory` - 可空结构体处理

可以通过自定义配置添加这些转换器：

```c#
services.ConfigureDefaultJson(options =>
{
    options.JsonSerializeOptions.Converters.Add(new LongToStringConverter());
    options.JsonDeserializeOptions.Converters.Add(new LongToStringConverter());
});
```

### 序列化与克隆

- 默认 `IJsonSerializer.ToJson` 将属性名和字典键转换为驼峰。若同一对象内的键映射到同名，例如 `Foo` 与 `foo`，则抛出 `System.Text.Json.JsonException`。不同对象可使用相同的键。
- `Clone` 保留原始字典键，并绕过内置的时间展示格式。调用方自定义的转换器和忽略规则仍可能影响克隆结果。
- 重复注册同一种实现时仍会依次执行配置委托。两个包同时注册时，单独解析 `IJsonSerializer` 得到最后注册的不同实现，解析 `IEnumerable<IJsonSerializer>` 可获取两者。

通过 `ConfigureDefaultJson` 追加的日期读取转换器优先于内置兼容读取器。自定义展示格式可能省略时区或毫秒，传输精确时间建议使用默认 ISO 格式。

### 源生成和 Native AOT

.NET 8 及以上禁用反射时，请注册包含所有根类型的源生成上下文。使用 `ToList<T>` 时也需登记 `List<T>`。

```csharp
services.ConfigureDefaultJson(options => options.PrependJsonSerializerContext(AppJsonContext.Default));

[JsonSerializable(typeof(MyObject))]
[JsonSerializable(typeof(List<MyObject>))]
internal partial class AppJsonContext : JsonSerializerContext { }
```

`JsonHelper.IsJsonString` 可独立校验 JSON 语法。静态 `JsonHelper.Clone` 不接收上下文，禁用反射时请使用已注册上下文的 `IJsonSerializer.Clone`。动态创建泛型的 `EnumStringConverterFactory` 和 `NullableStructConverterFactory` 不建议在 Native AOT 中使用。

### 1.3.2

- 保留默认驼峰输出，遇到重复键抛出异常。克隆保留字典原键、时间精度和偏移。
- 修复自定义日期格式、组合枚举、可空值转换及禁用反射时的 JSON 校验。
- 同一序列化器多次注册只保留一个服务描述。

查看[完整变更记录](https://github.com/azrng/nuget-packages/blob/master/src/Shared/Azrng.Core.Json/CHANGELOG.md)。
