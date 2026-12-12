# Common.Windows.Core

一个用于 Windows 平台的核心工具类库，提供硬件信息获取、网络检测、窗口管理等常用功能的封装。

## 支持的 .NET 版本

- .NET 6.0 Windows
- .NET 7.0 Windows
- .NET 8.0 Windows
- .NET 9.0 Windows

## 安装

```bash
dotnet add package Common.Windows.Core --version 0.0.6
```

## 功能特性

### 1. 硬件信息获取 (HardwareInfo)

获取 Windows 系统的硬件信息，用于设备标识和软件授权验证。

- 获取主机名
- 获取 CPU 处理器 ID
- 获取主硬盘序列号
- 获取 MAC 地址
- 获取 BIOS 序列号
- 生成设备指纹（SHA256 哈希）
- 检测软件安装状态

### 2. 网络检测 (NetWorkHelper)

检测网络连接状态的两种方式：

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

- Netbios API
- Shell 变更通知
- 网络状态检测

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
```

### 生成设备指纹

```csharp
// 使用默认硬件信息生成指纹
var fingerprint = HardwareInfo.GenerateFingerprint();

// 传入自定义信息时只使用这些值，不再查询硬件
var customFingerprint = HardwareInfo.GenerateFingerprint("customData1", "customData2");
```

### 检测软件安装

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
   - 默认按 CPU、BIOS、索引为 0 的磁盘、MAC 地址的顺序拼接，读取失败的字段为空字符串
   - 为兼容既有授权，字段之间没有分隔符。`("ab", "c")` 和 `("a", "bc")` 会生成相同指纹。硬件信息全部缺失时也会得到固定值，不能仅凭指纹判断设备唯一性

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

默认测试不锁定键盘鼠标。需要验证本机 WMI 查询和默认指纹时，在运行测试的进程中设置 `COMMON_WINDOWS_CORE_TEST_WMI=1`，未设置时跳过这 5 项测试。

## 版本历史

### 0.0.6 (最新)
- 优化生成指纹的方法

### 0.0.5
- 更新生成指纹的方法

### 0.0.4
- 信息获取增加异常处理

### 0.0.3
- 优化设备信息获取
- 增加生成设备指纹方法

### 0.0.2
- 支持 .NET 7、.NET 8、.NET 9

### 0.0.1
- 初始版本
- 仅支持 .NET 6

## 许可证

版权归 Azrng 所有
