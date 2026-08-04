using ShomuJimuInstaller.Infrastructure.Security;

namespace ShomuJimuInstaller.Infrastructure.Tests;

public sealed class CmsSignatureServiceTests
{
  [Fact]
  public void TrustedSelfSignedCertificate_Verifies()
  {
    using var certificate = TestCertificates.Create();
    var service = new CmsSignatureService();
    var content = "manifest"u8.ToArray();
    var signature = service.SignDetached(content, certificate);
    var result = service.VerifyDetached(content, signature, [certificate]);
    Assert.True(result.IsValid, result.Message);
  }

  [Fact]
  public void TamperedContent_IsRejected()
  {
    using var certificate = TestCertificates.Create();
    var service = new CmsSignatureService();
    var signature = service.SignDetached("manifest"u8, certificate);
    Assert.False(service.VerifyDetached("tampered"u8, signature, [certificate]).IsValid);
  }

  [Fact]
  public void UnknownSigner_IsRejected()
  {
    using var signer = TestCertificates.Create();
    using var other = TestCertificates.Create("CN=Other Root");
    var service = new CmsSignatureService();
    var content = "manifest"u8.ToArray();
    var signature = service.SignDetached(content, signer);
    Assert.False(service.VerifyDetached(content, signature, [other]).IsValid);
  }
}
