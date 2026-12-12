using Azrng.Security;
using Azrng.Security.Enums;
using System.Security.Cryptography;

namespace Common.Windows.Core.Test;

public class HardwareLicenseTest
{
    [Fact]
    public void License_VerifiesOnlyForOriginalFingerprint()
    {
        var (publicKey, privateKey) = RsaHelper.ExportBase64RsaKey();
        var fingerprint = HardwareInfo.GenerateFingerprint("测试设备", "A");
        var other = HardwareInfo.GenerateFingerprint("测试设备", "B");

        var license = RsaHelper.SignData(fingerprint, privateKey, HashAlgorithmName.SHA256, outputType: OutType.Hex);

        Assert.True(RsaHelper.VerifyData(fingerprint, license, publicKey, HashAlgorithmName.SHA256, signType: OutType.Hex));
        Assert.False(RsaHelper.VerifyData(other, license, publicKey, HashAlgorithmName.SHA256, signType: OutType.Hex));
    }
}
