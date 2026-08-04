using System.Reflection;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace ShomuJimuInstaller.Infrastructure.Security;

public sealed record TrustRootIssue(string Source, string Code);

public sealed record TrustRootLoadResult(
    IReadOnlyList<X509Certificate2> Certificates,
    IReadOnlyList<TrustRootIssue> Issues) : IDisposable
{
  public void Dispose()
  {
    foreach (var certificate in Certificates) certificate.Dispose();
  }
}

public static class TrustedRootProvider
{
  public static TrustRootLoadResult Load(Assembly assembly, string? externalDirectory = null)
  {
    var certificates = new List<X509Certificate2>();
    var issues = new List<TrustRootIssue>();
    foreach (var resourceName in assembly.GetManifestResourceNames()
        .Where(name => name.EndsWith(".cer", StringComparison.OrdinalIgnoreCase)))
    {
      try
      {
        using var stream = assembly.GetManifestResourceStream(resourceName)
            ?? throw new CryptographicException("resource missing");
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        AddRoot(certificates, X509CertificateLoader.LoadCertificate(memory.ToArray()), resourceName);
      }
      catch (Exception exception) when (exception is CryptographicException or IOException or InvalidOperationException)
      {
        issues.Add(new TrustRootIssue(resourceName, "EMBEDDED_ROOT_REJECTED"));
      }
    }

    if (!string.IsNullOrWhiteSpace(externalDirectory) && Directory.Exists(externalDirectory))
    {
      foreach (var path in Directory.EnumerateFiles(externalDirectory, "*.cer", SearchOption.TopDirectoryOnly))
      {
        try
        {
          AddRoot(certificates, X509CertificateLoader.LoadCertificateFromFile(path), Path.GetFileName(path));
        }
        catch (Exception exception) when (exception is CryptographicException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
          issues.Add(new TrustRootIssue(Path.GetFileName(path), "EXTERNAL_ROOT_REJECTED"));
        }
      }
    }

    var distinct = certificates
        .GroupBy(certificate => certificate.Thumbprint, StringComparer.OrdinalIgnoreCase)
        .Select(group => group.First())
        .ToList();
    foreach (var duplicate in certificates.Except(distinct)) duplicate.Dispose();
    return new TrustRootLoadResult(distinct, issues);
  }

  private static void AddRoot(ICollection<X509Certificate2> certificates, X509Certificate2 certificate, string source)
  {
    var constraints = certificate.Extensions.OfType<X509BasicConstraintsExtension>().SingleOrDefault();
    if (constraints?.CertificateAuthority != true)
    {
      certificate.Dispose();
      throw new InvalidOperationException($"信頼ルートは CA 証明書である必要があります: {source}");
    }
    if (DateTimeOffset.UtcNow < certificate.NotBefore || DateTimeOffset.UtcNow > certificate.NotAfter)
    {
      certificate.Dispose();
      throw new InvalidOperationException($"信頼ルートの有効期間外です: {source}");
    }
    certificates.Add(certificate);
  }
}
