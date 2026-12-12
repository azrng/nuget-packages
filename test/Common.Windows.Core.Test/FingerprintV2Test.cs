using Azrng.Security;
using Common.Windows.Core.Internal;

namespace Common.Windows.Core.Test;

public class FingerprintV2Test
{
    [Fact]
    public void CustomValues_PreserveUtf8ByteLengthsAndVersion()
    {
        Assert.Equal("v2:10516b10b1af20d1efaf1394c325df231f81865866885fcb399573b6b77947ac",
            HardwareInfo.GenerateFingerprintV2("设备A", "123"));
        Assert.Equal(HardwareInfo.GenerateFingerprint("ab", "c"), HardwareInfo.GenerateFingerprint("a", "bc"));
        Assert.NotEqual(HardwareInfo.GenerateFingerprintV2("ab", "c"), HardwareInfo.GenerateFingerprintV2("a", "bc"));
        Assert.NotEqual(HardwareInfo.GenerateFingerprintV2("x", ""), HardwareInfo.GenerateFingerprintV2("", "x"));
        Assert.NotEqual(HardwareInfo.GenerateFingerprintV2("a"), HardwareInfo.GenerateFingerprintV2(" a "));
    }

    [Fact]
    public void CustomValues_RejectMissingDataWithoutReadingHardware()
    {
        Assert.Throws<ArgumentException>(() => HardwareInfo.GenerateFingerprintV2(Array.Empty<string>()));
        Assert.Throws<ArgumentException>(() => HardwareInfo.GenerateFingerprintV2("", " "));
        Assert.Throws<ArgumentNullException>(() => HardwareInfo.GenerateFingerprintV2(values: null));
        Assert.Throws<System.Text.EncoderFallbackException>(() => HardwareInfo.GenerateFingerprintV2("\uD800"));
    }

    [Theory]
    [InlineData("", "", "")]
    [InlineData("00000000-0000-0000-0000-000000000000", "To be filled by O.E.M.", "Default string")]
    [InlineData("FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF", "00000", "System Serial Number")]
    [InlineData("invalid", "None", "Unknown")]
    public void Hardware_RejectsEmptyAndPlaceholderIdentifiers(string uuid, string board, string bios)
    {
        Assert.Throws<InvalidOperationException>(() => FingerprintV2.FromHardware(uuid, board, bios, Array.Empty<string>()));
    }

    [Fact]
    public void Hardware_FixedVectorsPreserveIssuedFingerprints()
    {
        // 独立按大端字节长度和 UTF-8 计算，锁定已签发授权所用的字段顺序和编码。
        const string uuid = "{12345678-9ABC-DEF0-1234-56789ABCDEF0}";
        var withoutMac = FingerprintV2.FromHardware(uuid, "  Board-01 ", "bios 02", Array.Empty<string>());
        var withMac = FingerprintV2.FromHardware(uuid, "BOARD-01", "BIOS 02",
            new[] { "aa:11:22:33:44:55", "00-11-22-33-44-55", "AA1122334455" });

        Assert.Equal("v2:843f8fbd2483f998fc3bf71049ac9b12fc0ffe9efe78602abb072cde57c37f4e", withoutMac);
        Assert.Equal("v2:5d3325fa2da7c38a11734880f8964065cac7b2602ebd7832e4ce11131e4db4ef", withMac);
    }

    [Fact]
    public void Hardware_InvalidMacCannotBeTheOnlyIdentifier()
    {
        var invalid = new[] { "", "00-00-00-00-00-00", "FF:FF:FF:FF:FF:FF", "112233", "GG1122334455" };
        Assert.Throws<InvalidOperationException>(() => FingerprintV2.FromHardware("", "", "", invalid));
        Assert.Equal(FingerprintV2.FromHardware("", "board", "", Array.Empty<string>()),
            FingerprintV2.FromHardware("", "board", "", invalid));
    }

    [Fact]
    public void PublicOverloads_RejectMissingOptionsAndNullElements()
    {
        Assert.Throws<ArgumentNullException>(() => HardwareInfo.GenerateFingerprintV2(options: null));
        Assert.Throws<ArgumentException>(() => HardwareInfo.GenerateFingerprintV2("设备", null, "产品"));
    }

    [Fact]
    public void Hardware_KeepsFieldPositionsAndSeparatesCustomValues()
    {
        var empty = Array.Empty<string>();
        var hardware = FingerprintV2.FromHardware("", " ABC ", "", empty);
        Assert.Equal(hardware, FingerprintV2.FromHardware("", "abc", "", empty));
        Assert.NotEqual(hardware, FingerprintV2.FromHardware("", "", "ABC", empty));
        Assert.NotEqual(hardware, HardwareInfo.GenerateFingerprintV2("", "ABC", ""));
    }

    [Fact]
    public void Hardware_OptionalMacOrderAndDuplicatesDoNotAffectHash()
    {
        Assert.False(new FingerprintOptions().IncludeMacAddress);
        var a = FingerprintV2.FromHardware("", "board", "", new[] { "112233445566", "AABBCCDDEEFF" });
        var b = FingerprintV2.FromHardware("", "board", "", new[] { "AA-BB-CC-DD-EE-FF", "112233445566", "aabbccddeeff" });
        Assert.Equal(a, b);
        Assert.NotEqual(a, FingerprintV2.FromHardware("", "board", "", Array.Empty<string>()));
    }

    [Fact]
    public void License_SignsVersionAndDigestTogether()
    {
        var (publicKey, privateKey) = RsaHelper.ExportBase64RsaKey();
        var id = HardwareInfo.GenerateFingerprintV2("本地测试");
        var signature = RsaHelper.QuickSign(id, privateKey);
        Assert.True(RsaHelper.QuickVerify(id, signature, publicKey));
        Assert.False(RsaHelper.QuickVerify(id[3..], signature, publicKey));
        Assert.False(RsaHelper.QuickVerify(HardwareInfo.GenerateFingerprint("本地测试"), signature, publicKey));
    }
}
