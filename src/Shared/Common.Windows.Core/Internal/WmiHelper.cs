using Azrng.Core.Helpers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Security;

namespace Common.Windows.Core.Internal;

internal static class WmiHelper
{
    internal static string ReadFirstProperty(string source, string property)
    {
        return Read($"SELECT {property} FROM {source}", row => row[property]?.ToString() ?? string.Empty,
            firstOnly: true).FirstOrDefault() ?? string.Empty;
    }

    internal static List<T> Read<T>(string query, Func<ManagementBaseObject, T> project, bool firstOnly = false)
    {
        var result = new List<T>();
        try
        {
            using var searcher = new ManagementObjectSearcher(query);
            using var items = searcher.Get();
            using var rows = items.GetEnumerator();
            while (rows.MoveNext())
            {
                using var row = rows.Current;
                result.Add(project(row));
                if (firstOnly)
                    break;
            }
        }
        catch (Exception ex) when (ex is ManagementException or COMException or UnauthorizedAccessException or SecurityException)
        {
            // 保持旧接口缺失字段的行为，不将设备标识和原始异常内容写入日志。
            LocalLogHelper.LogError($"读取 WMI {query} 失败，{ex.GetType().Name} (0x{ex.HResult:X8})");
        }

        return result;
    }
}
