using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace Common.Windows.Core.Internal;

internal static class FingerprintV2
{
    private static readonly Guid AllOnes = new("ffffffff-ffff-ffff-ffff-ffffffffffff");
    private static readonly Encoding Utf8 = new UTF8Encoding(false, true);

    internal static string FromHardware(string uuid, string board, string bios, IEnumerable<string> macAddresses)
    {
        var systemId = Guid.TryParse(uuid, out var id) && id != Guid.Empty && id != AllOnes
            ? id.ToString("D")
            : string.Empty;

        // 固定字段位置，不能让缺失的主板号与缺失的 BIOS 号产生相同输入。
        var fields = new List<string> { systemId, NormalizeSerial(board), NormalizeSerial(bios) };
        fields.AddRange(macAddresses.Select(mac => mac.Replace("-", "").Replace(":", "").ToUpperInvariant())
                                   .Where(mac => mac.Length == 12 && mac.All(Uri.IsHexDigit) &&
                                                 mac != "000000000000" && mac != "FFFFFFFFFFFF")
                                   .Distinct(StringComparer.Ordinal)
                                   .OrderBy(mac => mac, StringComparer.Ordinal));
        if (fields.All(string.IsNullOrEmpty))
            throw new InvalidOperationException("未获取到有效的硬件标识，无法生成 V2 设备指纹。");

        return Compute("hardware", fields);
    }

    internal static string FromCustom(string[] values)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (values.All(string.IsNullOrWhiteSpace) || Array.Exists(values, value => value == null))
            throw new ArgumentException("自定义指纹至少需要一个非空白值，且不能包含 null。", nameof(values));

        return Compute("custom", values);
    }

    private static string NormalizeSerial(string value)
    {
        var serial = value.Trim().ToUpperInvariant();
        if (serial is "TO BE FILLED BY O.E.M." or "TO BE FILLED BY OEM" or "DEFAULT STRING" or
            "SYSTEM SERIAL NUMBER" or "BASE BOARD SERIAL NUMBER" or "NONE" or "UNKNOWN" or "N/A" or "NOT SPECIFIED")
            return string.Empty;

        return serial.All(c => c is '0' or '-' or ' ') || serial.All(c => c == 'F') ? string.Empty : serial;
    }

    private static string Compute(string source, IEnumerable<string> values)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        // 来源和每个字段都编码为四字节大端长度加 UTF-8 内容，避免跨来源或字段拼接歧义。
        Span<byte> length = stackalloc byte[4];
        foreach (var value in values.Prepend("Common.Windows.Core/v2/" + source))
        {
            // 无效代理项不能被替换成同一个占位符，否则不同的输入仍可能合并。
            var bytes = Utf8.GetBytes(value);
            BinaryPrimitives.WriteInt32BigEndian(length, bytes.Length);
            hash.AppendData(length);
            hash.AppendData(bytes);
        }

        return "v2:" + Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
    }
}
