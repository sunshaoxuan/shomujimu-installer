using System.Security.Cryptography.X509Certificates;
using ShomuJimuInstaller.Infrastructure.Security;

namespace ShomuJimuInstaller.Infrastructure.Tests;

public sealed class TrustedRootProviderTests
{
  [Fact]
  public void Load_AcceptsExternalCaCertificate()
  {
    using var workspace = new TestWorkspace();
    using var certificate = TestCertificates.Create();
    var directory = workspace.PathOf("trust", "roots");
    Directory.CreateDirectory(directory);
    File.WriteAllBytes(Path.Combine(directory, "test.cer"), certificate.Export(X509ContentType.Cert));

    using var result = TrustedRootProvider.Load(typeof(TrustedRootProviderTests).Assembly, directory);

    Assert.Single(result.Certificates);
    Assert.Empty(result.Issues);
  }

  [Fact]
  public void Load_RejectsMalformedExternalCertificate()
  {
    using var workspace = new TestWorkspace();
    var directory = workspace.PathOf("trust", "roots");
    Directory.CreateDirectory(directory);
    File.WriteAllText(Path.Combine(directory, "invalid.cer"), "invalid");

    using var result = TrustedRootProvider.Load(typeof(TrustedRootProviderTests).Assembly, directory);

    Assert.Empty(result.Certificates);
    Assert.Contains(result.Issues, issue => issue.Code == "EXTERNAL_ROOT_REJECTED");
  }
}
