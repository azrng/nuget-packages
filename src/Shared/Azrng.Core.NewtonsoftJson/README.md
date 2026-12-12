## Azrng.Core.NewtonsoftJson

这是一个基于 Newtonsoft.Json 封装的 JSON 序列化库，提供了常用的 JSON 序列化和反序列化功能。

### 功能特性

- 基于成熟的 Newtonsoft.Json 库
- 支持多框架：.NET 6.0 / 7.0 / 8.0 / 9.0 / 10.0
- 内置常用 JSON 转换器
- 支持自定义序列化配置
- 提供对象深拷贝功能
- 默认使用 CamelCase 命名策略
- 默认时间格式为 "yyyy-MM-dd HH:mm:ss"

### 安装

通过 NuGet 安装:

```
Install-Package Azrng.Core.NewtonsoftJson -Version 1.3.2
```

或通过 .NET CLI:

```
dotnet add package Azrng.Core.NewtonsoftJson --version 1.3.2
```

### 使用方法

#### 基本配置

在 `Program.cs` 或 `Startup.cs` 中注册服务：

```c#
// 以下两种注册方式任选一种
services.ConfigureNewtonsoftJson();

// 自定义配置
services.ConfigureNewtonsoftJson(options =>
{
    // 自定义序列化选项
    options.JsonSerializeOptions.Formatting = Formatting.Indented;
    options.JsonDeserializeOptions.MissingMemberHandling = MissingMemberHandling.Error;
});
```

#### 在服务中使用

注入 `IJsonSerializer` 接口并在代码中使用：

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

除了通过依赖注入使用外，还提供了部分静态帮助类用于便利操作：

```c#
using Azrng.Core.NewtonsoftJson.Utils;

// JSON 转列表
var list = JsonHelper.ToList<MyObject>("[{\"Name\":\"item1\"},{\"Name\":\"item2\"}]");

// 验证 JSON 格式
bool isValid = JsonHelper.IsJsonString(json);
bool isArray = JsonHelper.IsJArrayString(json);
```

**注意**：其他序列化操作（如对象转 JSON、JSON 转对象、对象深拷贝）建议使用依赖注入的 `IJsonSerializer` 接口，以获得更好的可维护性和一致性。

该库包含以下内置转换器：

- `LongToStringConverter` - 长整型与字符串互转

可以通过自定义配置添加这些转换器：

```c#
services.ConfigureNewtonsoftJson(options =>
{
    options.JsonSerializeOptions.Converters.Add(new LongToStringConverter());
    options.JsonDeserializeOptions.Converters.Add(new LongToStringConverter());
});
```

### 依赖包

- Azrng.Core
- Newtonsoft.Json

### 序列化与克隆

- 默认 `IJsonSerializer.ToJson` 将属性名和字典键转换为驼峰。若同一对象内的键映射到同名，例如 `Foo` 与 `foo`，则抛出 `Newtonsoft.Json.JsonSerializationException`。不同对象可使用相同的键。
- `Clone` 保留原始字典键，并绕过内置的时间展示格式。调用方自定义的转换器和忽略规则仍可能影响克隆结果。
- 重复注册同一种实现时仍会依次执行配置委托。两个包同时注册时，单独解析 `IJsonSerializer` 得到最后注册的不同实现，解析 `IEnumerable<IJsonSerializer>` 可获取两者。

默认时间输出仍为 `yyyy-MM-dd HH:mm:ss`，适合展示。需要在接口中保留时区和小数秒时，请替换默认的 `IsoDateTimeConverter` 并配置往返格式。`LongToStringConverter` 仅处理 `long`，只接受整数或整数字符串。`JsonConverterLong` 还支持 `long?` 的 `null` 值。布尔值、浮点数、无效文本和溢出均抛出 `JsonSerializationException`。

静态 `JsonHelper.Serialize` 未指定参数时沿用原始名称。需要与注入的实例保持相同命名时，请传入对应的 `JsonSerializeOptions`。校验函数依照 Json.NET 的语法解析完整文档。

### 1.3.2

- 保留默认驼峰输出，遇到重复键抛出异常。克隆保留字典原键、时间精度和偏移。
- 统一长整型转换器的输入校验，修复 JSON 数组和空白文本的误判。
- 同一序列化器多次注册只保留一个服务描述。

查看[完整变更记录](https://github.com/azrng/nuget-packages/blob/master/src/Shared/Azrng.Core.NewtonsoftJson/CHANGELOG.md)。
