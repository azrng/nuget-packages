# Common.Windows.Core 架构与原理说明

## 项目概述

Common.Windows.Core 是一个专门为 Windows 平台设计的 .NET 工具类库，通过封装 Windows API 和 WMI (Windows Management Instrumentation) 接口，提供硬件信息获取、网络检测、窗口管理等常用功能。

## 设计目标

1. **简化 Windows API 调用** - 将复杂的 Win32 API 和 WMI 查询封装为简单的静态方法
2. **跨版本兼容** - 目标为 .NET 6/7/8/9/10 Windows（2026-12-12 核对）
3. **统一异常处理** - 提供一致的错误处理机制
4. **可扩展性** - 模块化设计，各功能独立

## 0.1.0 接口设计

本次以新增接口的方式扩展包，保留 0.0.6 的公开签名和默认指纹输出。新增 .NET 10 Windows 目标，原有框架继续使用各自版本的 System.Management。NetBIOS 入口和相关类型只发出弃用警告。

| 入口 | 输入、结果与失败约定 |
| --- | --- |
| `HardwareInfo.GenerateFingerprintV2` | 无参读取硬件，`FingerprintOptions` 可选择加入 MAC。自定义字符串按原顺序编码，显式传入空数组或全空值抛出 `ArgumentException`，硬件标识均无效抛出 `InvalidOperationException`。签名覆盖整个 `v2:` 前缀与摘要。 |
| `HardwareInfo.GetHardwareInfo()` | 同步采集硬件快照，复用同次处理器与磁盘查询。单独提供主板、UUID、CPU 名称、物理内存和磁盘查询。 |
| `SystemInfoHelper.GetSystemInfo()` | 获取操作系统版本与架构、启动时间估计值（UTC）、运行时长、远程会话及电源状态。系统无法提供电量时使用可空值。 |
| `NetWorkHelper` | 使用系统网卡信息列出地址和 IPv4 网关。异步 Ping 和单个服务 TCP 连通性检查传入超时与取消令牌，超时或网络不可达返回 false，调用方取消则抛出取消异常。 |
| `SoftwareHelper` | 只读查询当前用户及本机的卸载项，区分注册表视图，按显示名称忽略大小写匹配。旧 `CheckInstall` 继续只查本机并验证文件存在。 |

## 项目结构

```
Common.Windows.Core/
├── HardwareInfo.cs              # 硬件信息获取
├── SystemInfoHelper.cs          # 系统快照和电源状态
├── SoftwareHelper.cs            # 用户与本机卸载项
├── Models/                      # 查询结果模型
├── Options/                     # 指纹选项
├── Internal/                    # WMI、Win32 原生结构与 V2 编码
├── NetWorkHelper.cs             # 网络连接检测
├── BlockKeyboardHelper.cs       # 键盘鼠标锁定（类名实际为 BlockKeyboardMouseHelper）
├── WindowsPermissionHelper.cs   # Windows 权限检测
├── Win32APIConfigHelper.cs      # Win32 API 底层封装
├── WindowEnumerator.cs          # 窗口枚举与管理
├── WindowsConfigConst.cs        # 配置常量
└── Common.Windows.Core.csproj   # 项目配置
```

## 核心模块设计

### 1. 硬件信息模块 (HardwareInfo)

#### 架构设计

```
HardwareInfo
    ├── WMI 查询层
    │   ├── ManagementObjectSearcher
    │   └── ManagementObject
    ├── 数据提取层
    │   ├── GetHostName()
    │   ├── GetCpuId()
    │   ├── GetMainDiskId()
    │   ├── GetMacAddress()
    │   └── GetBiosSerial()
    └── 应用层
        ├── GenerateFingerprint()
        └── CheckInstall()
```

#### 技术原理

**WMI (Windows Management Instrumentation)**

WMI 是 Windows 管理服务的核心组件，提供了统一的系统管理接口。本项目通过 `System.Management` 命名空间访问 WMI。

```csharp
// WMI 查询示例
using var searcher = new ManagementObjectSearcher("Select ProcessorId From Win32_processor");
using var items = searcher.Get();
```

**常用 WMI 类**

| WMI 类 | 用途 | 查询字段 |
|--------|------|----------|
| Win32_processor | CPU 信息 | ProcessorId |
| Win32_DiskDrive | 硬盘信息 | SerialNumber |
| Win32_NetworkAdapter | 网络适配器 | MACAddress |
| Win32_BIOS | BIOS 信息 | SerialNumber |

#### 旧版设备指纹生成

1. 未传入参数时，依次读取 CPU 编号、BIOS 序列号、索引为 0 的磁盘序列号和首个具有 MAC 地址的网卡的地址。WMI 查询只取第一行，读取失败的字段使用空字符串。
2. 指定一个或多个值时，直接按参数顺序拼接，跳过硬件查询。两种方式都保留原始空白，不加分隔符。
3. 追加 `WindowsConfigConst.Salt`，对 UTF-8 字节调用 `SHA256.HashData`，将结果转为 64 个小写十六进制字符。修改顺序、序列化方式或盐值会使既有授权对应的指纹发生变化。

#### V2 设备指纹

1. 硬件模式依次使用 `Win32_ComputerSystemProduct.UUID`、`Win32_BaseBoard.SerialNumber` 和 `Win32_BIOS.SerialNumber`。UUID 统一为小写连字符格式，序列号去除首尾空白并转大写。过滤无效字段后保留其空位置。如果启用网卡选项，排除回环和隧道，追加去重并按序排列的有效 MAC，虚拟网卡也可能参与。
2. 自定义模式不读取硬件，不调整空白、大小写和顺序。首字段为 `Common.Windows.Core/v2/custom` 或 `Common.Windows.Core/v2/hardware`，用于区分两种来源。
3. 每个字段（含首字段）使用 4 字节大端长度加严格 UTF-8 字节，长度按字节计。顺序累加 SHA-256，返回 `v2:` 加小写十六进制摘要。签名和验签由调用方负责，旧版和新版摘要不可互相转换。

#### 软件安装检测

`SoftwareHelper` 先查 HKCU，再查 HKLM。相同用户卸载项可能在两个视图出现，按子键名和登记内容去重。精确名称匹配在前，其余子串匹配按读取顺序保留。查询只读取登记信息。

`CheckInstall` 只读访问 `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall`。按 [Windows 注册表视图](https://learn.microsoft.com/en-us/windows/win32/winprog64/accessing-an-alternate-registry-view)先查 32 位视图，在 64 位系统上再查 64 位视图。

- 按 `DisplayName` 做忽略大小写的子串匹配。无法读取单个卸载项时继续枚举。
- `InstallLocation` 表示安装目录。去除外层引号后直接拼接相对文件路径，目录结尾是否带反斜杠均可。
- 仅在文件存在时写入输出路径并停止枚举。没有匹配项时返回 `false` 和空字符串。

### 2. 网络检测模块 (NetWorkHelper)

`GetNetworkAdapters()` 使用 `NetworkInterface` 获取网卡和地址，不调用 NetBIOS。网关取运行中非回环接口登记的第一个 IPv4 网关，不能据此推断特定目标的路由。

`PingAsync` 与 `CheckTcpConnectionAsync` 共享超时和调用方取消处理。Ping 仅尝试解析结果中的第一个地址。.NET 8 及以上向 Ping 传入取消令牌，.NET 6/7 在请求发出后可取消等待，底层 ICMP 请求仍可能持续到超时。

#### 架构设计

```
NetWorkHelper
    ├── Ping 方式
    │   ├── System.Net.NetworkInformation.Ping
    │   └── 发送 ICMP 请求到目标主机
    └── Win32 API 方式
        └── InternetGetConnectedState (wininet.dll)
```

#### 技术原理

**方式一：Ping 检测**

`PingCheckNet` 用一次性 `Ping` 实例向 `www.baidu.com` 发送 ICMP 请求，仅收到成功应答时返回 `true`。目标禁用 ICMP 或防火墙拦截都可能导致检测失败。

**方式二：Win32 API 检测**

```csharp
[DllImport("wininet.dll")]
public static extern bool InternetGetConnectedState(out int connectionDescription, int reservedValue);

public static bool IsNetworkAvailable()
{
    return Win32ApiConfigHelper.InternetGetConnectedState(out _, 0);
}
```

`IsNetworkAvailable()` 只返回系统报告的连接状态，未验证目标主机是否可达。

### 3. 键盘鼠标锁定模块 (BlockKeyboardMouseHelper)

#### 架构设计

```
BlockKeyboardMouseHelper
    ├── 权限检查
    │   └── WindowsPermissionHelper.IsAdministrator()
    └── Win32 API 调用
        └── BlockInput (user32.dll)
```

#### 技术原理

通过调用 user32.dll 中的 `BlockInput` 函数实现：

```csharp
[DllImport("user32.dll", EntryPoint = "BlockInput")]
private static extern bool BlockInput(bool fBlockIt);
```

**使用限制**

1. 包在权限检查通过后才调用系统 API，`Off()` 和 `On()` 返回 [BlockInput](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-blockinput) 的执行结果。
2. 锁定成功后应在同一线程的 `finally` 中恢复输入。自动化测试用委托模拟系统调用，避免阻塞桌面操作。

### 4. 权限检测模块 (WindowsPermissionHelper)

#### 技术原理

通过 .NET 的 Windows 身份验证 API 检测：

```csharp
public static bool IsAdministrator()
{
    using var current = WindowsIdentity.GetCurrent();
    var windowsPrincipal = new WindowsPrincipal(current);
    return windowsPrincipal.IsInRole(WindowsBuiltInRole.Administrator);
}
```

**检测流程**

```
1. 获取当前 Windows 身份标识
2. 创建 WindowsPrincipal 对象
3. 检查是否属于 Administrator 角色
4. 返回检测结果
```

### 5. 窗口枚举模块 (WindowEnumerator)

#### 架构设计

```
WindowEnumerator
    ├── Win32 API 层
    │   ├── EnumWindows() - 枚举窗口
    │   ├── GetWindowText() - 获取窗口标题
    │   ├── GetClassName() - 获取窗口类名
    │   ├── IsWindowVisible() - 检测可见性
    │   └── GetWindowRect() - 获取窗口位置和尺寸
    ├── 数据结构层
    │   └── WindowInfo (窗口信息结构体)
    └── 应用层
        ├── FindAll() - 查找所有窗口
        ├── ExistWindowsForTitle() - 检查窗口是否存在
        └── CheckMousePosition() - 检查鼠标位置
```

#### 技术原理

**窗口枚举流程**

- `EnumWindows` 使用指针宽度的回调参数。两个入口均保留 `GetParent() == IntPtr.Zero` 的窗口，通过 [GetWindowTextLengthW](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-getwindowtextlengthw) 获取标题长度，使用 Unicode 版本的 `GetWindowText` 和 `GetClassName`。
- `ExistWindowsForTitle` 跳过隐藏窗口，仅比较非空标题的前缀，匹配后立即结束枚举。最小化窗口仍可参与匹配。
- `FindAll()` 默认排除隐藏、无标题和最小化窗口。传入谓词时，先收集窗口快照，再在托管代码中调用谓词，避免调用方的异常跨越原生回调边界。

**WindowInfo 结构体**

```csharp
public readonly struct WindowInfo
{
    public IntPtr Hwnd { get; }        // 窗口句柄
    public string ClassName { get; }   // 窗口类名
    public string Title { get; }       // 窗口标题
    public bool IsVisible { get; }     // 是否可见
    private Rectangle Bounds { get; }  // 位置和尺寸
    public bool IsMinimized { get; }   // 是否最小化
}
```

枚举时由 [IsIconic](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-isiconic) 判断最小化状态。调用方直接使用公开构造函数时，沿用矩形左上角为 `(-32000, -32000)` 的判断约定。

### 6. Win32 API 封装模块 (Win32ApiConfigHelper)

#### 设计目的

统一封装 Win32 API 调用，避免其他模块直接处理 P/Invoke 细节。

#### 封装的 API

| API | DLL | 用途 |
|-----|-----|------|
| Netbios | NETAPI32.DLL | 旧版 NetBIOS 入口，硬件查询使用 WMI |
| SHChangeNotify | shell32.dll | 向 Shell 发送变更通知，安装检测无需调用 |
| InternetGetConnectedState | wininet.dll | 检测网络连接状态 |

#### 数据结构

**Ncb (Network Control Block)**

现有公开的 `Ncb` 和 `LanaEnum` 存在封送布局限制。对照 [Windows SDK 的 nb30.h](https://github.com/microsoft/win32metadata/blob/main/generation/WinSDK/RecompiledIdlHeaders/um/nb30.h)，64 位 `NCB` 的保留区为 18 字节，包内固定为 10 字节。`LANA_ENUM` 的数组应包含 255 个元素，包内为 254 个。避免用这些结构直接分配原生缓冲区。

```csharp
[StructLayout(LayoutKind.Sequential)]
public struct Ncb
{
    public byte ncb_command;      // 命令码
    public byte ncb_retcode;      // 返回码
    public byte ncb_lsn;          // 本地会话号
    public byte ncb_num;          // 网络号
    public IntPtr ncb_buffer;     // 缓冲区指针
    public ushort ncb_length;     // 缓冲区长度
    // ... 其他字段
}
```

**AdapterStatus**

```csharp
[StructLayout(LayoutKind.Sequential)]
public struct AdapterStatus
{
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 6)]
    public byte[] adapter_address;  // MAC 地址
    // ... 其他状态信息
}
```

### 7. 配置常量模块 (WindowsConfigConst)

`Salt` 是用于兼容既有指纹的固定常量，不具备保密性。

## 依赖关系图

```
┌─────────────────────────────────────────────────────────┐
│                  Common.Windows.Core                     │
└─────────────────────────────────────────────────────────┘
                            │
                            ├── System.Management (WMI)
                            │
                            ├── System.Runtime.InteropServices (P/Invoke)
                            │
                            ├── System.Net.NetworkInformation (Ping)
                            │
                            ├── System.Security.Principal (权限检测)
                            │
                            ├── Microsoft.Win32 (注册表)
                            │
                            └── Azrng.Core (日志)
                                      └── Helpers
                                          └── LocalLogHelper
```

## 技术栈

| 技术 | 用途 |
|------|------|
| **C#** | 主要开发语言 |
| **.NET 6/7/8/9/10 Windows** | 目标框架 |
| **P/Invoke** | 调用 Win32 API |
| **WMI** | 硬件信息查询 |
| **SHA256** | 设备指纹哈希 |
| **注册表** | 软件安装检测 |

## 设计模式

### 1. 静态工具类模式

所有功能类都使用静态方法，无需实例化：

```csharp
public class HardwareInfo
{
    public static string GetCpuId() { ... }
}
```

**优点**：
- 简单易用
- 无状态管理
- 性能开销小

### 2. 外观模式 (Facade Pattern)

通过 `Win32ApiConfigHelper` 统一封装底层 API 调用：

```
高层模块 → Win32ApiConfigHelper → Win32 API
```

### 3. 结构体模式 (Struct Pattern)

使用只读结构体存储窗口信息：

```csharp
public readonly struct WindowInfo { ... }
```

**优点**：
- 值类型，无堆分配
- 线程安全
- 不可变性

## 异常处理与资源释放

- 硬件字段沿用读取失败返回空字符串的约定，日志只记录 WMI 查询目标、异常类型和错误码。
- 查询器、结果集、枚举器、首行对象、注册表键、Windows 身份和 Ping 实例均由相应调用释放。安装检测提前返回时也会释放枚举器持有的键。
- 设备指纹中的硬件字段可能全部为空，拼接时也保留了旧版的字段边界歧义。需要判断授权时，由调用方先验证输入的可用性，再验证签名。

## 扩展性设计

### 添加新硬件信息获取方法

仅需返回首条记录的字段时，复用 `WmiHelper.ReadFirstProperty`。新字段不自动加入默认指纹。

### 添加新的 Win32 API 封装

新增的底层接口和结构放入 `Internal/NativeMethods.cs`。公开方法将原生值转成具名模型，例如电量未知时返回 null。原生内存或电源查询失败时保留 Win32 错误码。

## 最佳实践

### 1. 始终检查返回值

```csharp
var cpuId = HardwareInfo.GetCpuId();
if (string.IsNullOrEmpty(cpuId))
{
    // 处理获取失败的情况
}
```

### 2. 敏感操作前检查权限

检查 `Off()` 的结果，锁定成功后按 README 示例用同一线程恢复输入。

### 3. 使用自定义指纹参数

```csharp
// 针对特定应用场景生成指纹
var appFingerprint = HardwareInfo.GenerateFingerprint(
    HardwareInfo.GetCpuId(),
    "MyAppSpecificSalt"
);
```

## 未来扩展方向

1. **更多硬件信息** - 显卡信息等
2. **更多窗口操作** - 窗口置顶、最小化、最大化等
3. **进程管理** - 进程枚举、启动、关闭等
4. **注册表操作** - 更完善的注册表读写封装
5. **系统服务管理** - 服务安装、启动、停止等

## 参考资料

- [WMI Reference](https://docs.microsoft.com/en-us/windows/win32/wmisdk/wmi-reference)
- [Win32 API Reference](https://docs.microsoft.com/en-us/windows/win32/api/)
- [P/Invoke Documentation](https://docs.microsoft.com/en-us/dotnet/standard/native-interop/pinvoke)
- [.NET Documentation](https://docs.microsoft.com/en-us/dotnet/)
