# Common.Windows.Core

一个用于 Windows 平台的核心工具类库，提供硬件信息获取、网络检测、窗口管理等常用功能的封装。

## 目标框架（2026-12-12 核对）

- .NET 6.0 Windows
- .NET 7.0 Windows
- .NET 8.0 Windows
- .NET 9.0 Windows
- .NET 10.0 Windows

## 安装

```bash
dotnet add package Common.Windows.Core --version 0.1.0
```

## 功能特性

### 1. 硬件信息获取 (HardwareInfo)

获取 Windows 系统的硬件信息，用于设备标识和软件授权验证。

- 获取主机名
- 获取 CPU 处理器 ID
- 获取主硬盘序列号
- 获取 MAC 地址
- 获取 BIOS 序列号
- 获取主板序列号、系统 UUID、处理器名称、物理内存及磁盘列表
- 生成旧版或 V2 设备指纹（SHA-256）
- 检测软件安装状态

### 2. 网络检测 (NetWorkHelper)

列出网卡、IPv4 地址和网关，支持异步 Ping 和单个服务的 TCP 连通性检测。保留以下旧入口。

- Ping 方式检测（简单易用）
- Win32 API 检测（返回系统报告的连接状态）

### 3. 键盘鼠标锁定 (BlockKeyboardMouseHelper)

锁定/解锁键盘和鼠标输入（需要管理员权限）。

### 4. Windows 权限检测 (WindowsPermissionHelper)

检测当前进程是否以管理员权限运行。

### 5. 窗口枚举与管理 (WindowEnumerator)

枚举和管理 Windows 窗口：

- 枚举所有可见窗口
- 检查指定窗口是否存在
- 获取窗口句柄、类名、标题、可见性和最小化状态
- 检查鼠标位置是否在指定范围内

### 6. Win32 API 封装 (Win32ApiConfigHelper)

封装常用的 Win32 API 调用：

- 已弃用的 NetBIOS 接口，仅保留旧版兼容性
- Shell 变更通知
- 网络状态检测

### 7. 系统信息和安装清单

- `SystemInfoHelper` 查询 Windows 版本、架构、运行时长、远程会话和电源状态。
- `SoftwareHelper` 读取当前用户与本机登记的卸载项，支持按显示名称查询。

## 使用示例

### 硬件信息获取

```csharp
using Common.Windows.Core;

// 获取主机名
var hostName = HardwareInfo.GetHostName();

// 获取 CPU ID
var cpuId = HardwareInfo.GetCpuId();

// 获取主硬盘序列号
var diskId = HardwareInfo.GetMainDiskId();

// 获取 MAC 地址
var macAddress = HardwareInfo.GetMacAddress();

// 获取 BIOS 序列号
var biosSerial = HardwareInfo.GetBiosSerial();

// 批量查看时一次采集，避免重复查询同一个硬件字段
var hardware = HardwareInfo.GetHardwareInfo();
var memoryBytes = hardware.Memory.TotalBytes;
var disks = hardware.Disks;
```

### 系统信息

```csharp
var system = SystemInfoHelper.GetSystemInfo();
var build = system.OperatingSystem.Version.Build;
var bootUtc = system.BootTime;
var sessionIsRemote = system.IsRemoteSession;
int? batteryPercent = system.PowerStatus.BatteryPercent;
```

### 生成设备指纹

旧许可证继续使用原来的算法，原始输入顺序和格式保持不变。

```csharp
// 使用默认硬件信息生成指纹
var fingerprint = HardwareInfo.GenerateFingerprint();

// 传入自定义信息时只使用这些值，不再查询硬件
var customFingerprint = HardwareInfo.GenerateFingerprint("customData1", "customData2");
```

新许可证可使用 V2。返回值为 `v2:` 加 64 个小写十六进制字符。签发和验签时使用完整字符串，按许可证中已签名的版本选择算法。旧摘要无法直接换算成新版摘要，需要重新采集并签发。

```csharp
// 默认使用系统 UUID、主板序列号和 BIOS 序列号
var deviceId = HardwareInfo.GenerateFingerprintV2();

// 需要绑定网卡时显式启用，此后增删网卡可能改变指纹
var withMac = HardwareInfo.GenerateFingerprintV2(new FingerprintOptions { IncludeMacAddress = true });

// 自定义值保留原始顺序、大小写和空白，不读取硬件
var customId = HardwareInfo.GenerateFingerprintV2("产品编号", "设备编号");
```

- 默认模式过滤全零 UUID 和常见厂商占位值。没有有效硬件标识会抛出 `InvalidOperationException`，调用方应提示重新采集或走人工授权流程。
- 自定义模式为每个字段写入 UTF-8 字节长度，`("ab", "c")` 与 `("a", "bc")` 的指纹不同。显式传入空数组、全空白值、包含 null 或无效 Unicode 的数组会抛出 `ArgumentException` 或其派生异常。
- 设备指纹无法保证全局唯一。不要将硬件序列号、完整快照或授权数据写入日志。

### 检测软件安装

```csharp
var installed = SoftwareHelper.GetInstalledSoftware();
var matches = SoftwareHelper.FindInstalledSoftware("Visual Studio");
var exists = SoftwareHelper.IsInstalled("Visual Studio");
var version = SoftwareHelper.GetSoftwareVersion("Visual Studio");
var location = SoftwareHelper.GetInstallLocation("Visual Studio");
```

按显示名称做忽略大小写的子串查找，完全匹配优先，再按当前用户、本机的顺序返回。查询版本或目录取第一项，缺失时返回空字符串。软件未登记卸载项时无法通过此方法发现。需要确认磁盘上文件存在时可使用旧入口。

从本机 `HKLM` 的卸载项中按显示名称匹配软件，忽略大小写。第二个参数是安装目录下的相对路径，不接受绝对路径和 `..` 路径段。找不到对应文件时返回 `false`，输出路径为空字符串。

```csharp
// 假设安装项的 InstallLocation 指向应用根目录
if (HardwareInfo.CheckInstall("Visual Studio", @"Common7\IDE\devenv.exe", out string installPath))
{
    Console.WriteLine($"软件已安装，路径: {installPath}");
}
```

### 网络检测

```csharp
// 使用 Ping 方式检测网络
bool isOnline = NetWorkHelper.PingCheckNet();

// 使用 Win32 API 检测网络
bool isAvailable = NetWorkHelper.IsNetworkAvailable();
```

异步调用示例使用本机回环地址。将端口替换为实际服务端口。

```csharp
var adapters = NetWorkHelper.GetNetworkAdapters();
var localAddresses = NetWorkHelper.GetLocalIPv4Addresses();
var gateway = NetWorkHelper.GetDefaultGateway();
var timeout = TimeSpan.FromSeconds(3);
using var cancellation = new CancellationTokenSource();
var replied = await NetWorkHelper.PingAsync("127.0.0.1", timeout, cancellation.Token);
var reachable = await NetWorkHelper.CheckTcpConnectionAsync("127.0.0.1", 8080, timeout, cancellation.Token);
```

超时范围为 1 至 2147483647 毫秒，包含名称解析。超时或网络不可达时返回 `false`，主动取消抛出 `OperationCanceledException`。TCP 检查只确认可以建立连接。网关取运行中的非回环接口配置的首个 IPv4 网关，缺失时为 `null`，多网卡时具体路由由系统选择。

### 键盘鼠标锁定

```csharp
// 仅在确需锁定输入的同步操作中使用，并由同一线程解锁
if (BlockKeyboardMouseHelper.Off())
{
    try
    {
        // 在此执行短时间的同步操作
    }
    finally
    {
        if (!BlockKeyboardMouseHelper.On())
            Console.Error.WriteLine("系统未能恢复键盘和鼠标输入");
    }
}
```

### 权限检测

```csharp
// 检查是否以管理员权限运行
if (WindowsPermissionHelper.IsAdministrator())
{
    Console.WriteLine("当前具有管理员权限");
}
else
{
    Console.WriteLine("当前不是管理员权限");
}
```

### 窗口枚举

```csharp
// 获取可见、未最小化且标题非空的窗口
var windows = WindowEnumerator.FindAll();

foreach (var window in windows)
{
    Console.WriteLine($"标题: {window.Title}");
    Console.WriteLine($"类名: {window.ClassName}");
    Console.WriteLine($"句柄: {window.Hwnd}");
    Console.WriteLine($"可见: {window.IsVisible}");
    Console.WriteLine($"最小化: {window.IsMinimized}");
}

// 按区分大小写的标题前缀查找可见窗口，包含最小化窗口
bool exists = WindowEnumerator.ExistWindowsForTitle("Notepad");

// 检查鼠标位置是否在指定范围内
bool inRange = WindowEnumerator.CheckMousePosition(mouseX, mouseY, 0, 100, 0, 100);

// 使用自定义条件查找窗口
var specificWindows = WindowEnumerator.FindAll(w =>
    w.Title.Contains("Chrome") && w.IsVisible);
```

## 依赖项

- `System.Management` - 用于 WMI 查询获取硬件信息
- `Azrng.Core` - 记录硬件与注册表读取失败的日志

## 注意事项

1. **硬件信息获取**
   - 部分 WMI 查询可能需要管理员权限
   - 虚拟机环境下的硬件信息可能与物理机不同
   - 旧版指纹默认按 CPU、BIOS、索引为 0 的磁盘、MAC 地址的顺序拼接，读取失败的字段为空字符串
   - 为兼容既有授权，旧版字段之间没有分隔符。`("ab", "c")` 和 `("a", "bc")` 会生成相同指纹。硬件信息全部缺失时也会得到固定值，不能仅凭指纹判断设备唯一性

2. **网络检测**
   - `PingCheckNet()` 会向 `www.baidu.com` 发送请求，结果可能受防火墙影响
   - Win32 API 方式在某些环境下可能不准确

3. **键盘鼠标锁定**
   - 必须以管理员权限运行
   - 某些场景下可能失效（如 Ctrl+Alt+Del）
   - 检查锁定和解锁的返回值，避免在两次调用之间使用 `await` 切换线程

4. **窗口枚举**
   - 仅枚举没有父窗口和所有者的顶层窗口
   - `FindAll(match)` 使用自定义条件替代默认筛选，可查看隐藏窗口和无标题窗口

5. **NetBIOS 互操作**
   - `Ncb` 在 64 位进程中的布局和 `LanaEnum` 的数组长度与 [Windows SDK](https://github.com/microsoft/win32metadata/blob/main/generation/WinSDK/RecompiledIdlHeaders/um/nb30.h) 不一致。请避免直接使用这两个结构进行原生调用。获取 MAC 地址可使用 `HardwareInfo.GetMacAddress()`

## 本地测试

在 Windows 上从仓库根目录运行测试。测试工程覆盖 .NET 6 至 10，需要安装对应运行时。只验证单个框架时，可在命令末尾加 `-f net8.0-windows`。

```powershell
dotnet test test/Common.Windows.Core.Test/Common.Windows.Core.Test.csproj -c Release -p:GeneratePackageOnBuild=false
```

默认测试通过本机回环地址验证 Ping 和 TCP，使用临时窗口验证标题和可见性。键鼠测试模拟原生调用的返回值，不会锁定输入设备。

如需核对本机数据，在运行测试前按需设置以下开关。未设为 `1` 的组会跳过。

```powershell
# 通过 WMI 核对硬件、磁盘、系统快照和设备指纹
$env:COMMON_WINDOWS_CORE_TEST_WMI = '1'
# 只读核对当前用户和本机的卸载项、网卡、IPv4 地址和网关
$env:COMMON_WINDOWS_CORE_TEST_LOCAL = '1'
```

## 当前版本

### 0.1.0

- 新增 V2 设备指纹，保留旧指纹和已有授权校验方式。
- 新增硬件与系统快照、网卡信息、异步连通性检查及当前用户和本机的软件查询。
- 增加 .NET 10 Windows 目标。旧 NetBIOS 接口标记为弃用。
- 修复安装路径、窗口标题和最小化判断、键鼠操作结果误报，改进资源释放。

[查看完整变更记录](https://github.com/azrng/nuget-packages/blob/master/src/Shared/Common.Windows.Core/CHANGELOG.md)

## 许可证

版权归 Azrng 所有
