using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace ShomuJimuInstaller.Infrastructure.Security;

public sealed record SignatureVerificationResult(bool IsValid, string Message, string? SignerThumbprint = null);

public sealed class CmsSignatureService
{
  public byte[] SignDetached(ReadOnlySpan<byte> content, X509Certificate2 signingCertificate)
  {
    if (!signingCertificate.HasPrivateKey)
      throw new ArgumentException("署名証明書に秘密鍵がありません。", nameof(signingCertificate));

    var cms = new SignedCms(new ContentInfo(content.ToArray()), detached: true);
    var signer = new CmsSigner(SubjectIdentifierType.IssuerAndSerialNumber, signingCertificate)
    {
      IncludeOption = X509IncludeOption.EndCertOnly
    };
    cms.ComputeSignature(signer);
    return cms.Encode();
  }

  public SignatureVerificationResult VerifyDetached(
      ReadOnlySpan<byte> content,
      ReadOnlySpan<byte> signature,
      IReadOnlyCollection<X509Certificate2> trustRoots,
      DateTimeOffset? verificationTime = null)
  {
    if (trustRoots.Count == 0) return new(false, "信頼証明書が登録されていません。");

    try
    {
      var cms = new SignedCms(new ContentInfo(content.ToArray()), detached: true);
      cms.Decode(signature.ToArray());
      cms.CheckSignature(verifySignatureOnly: true);
      if (cms.SignerInfos.Count != 1) return new(false, "署名者は 1 件である必要があります。");

      var signer = cms.SignerInfos[0].Certificate;
      if (signer is null) return new(false, "署名証明書がありません。");

      var now = verificationTime ?? DateTimeOffset.UtcNow;
      if (now < signer.NotBefore || now > signer.NotAfter)
        return new(false, "署名証明書の有効期間外です。", signer.Thumbprint);

      using var chain = new X509Chain();
      chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
      chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
      chain.ChainPolicy.VerificationTime = now.UtcDateTime;
      foreach (var root in trustRoots) chain.ChainPolicy.CustomTrustStore.Add(root);
      foreach (var certificate in cms.Certificates)
      {
        if (!trustRoots.Any(root => string.Equals(root.Thumbprint, certificate.Thumbprint, StringComparison.OrdinalIgnoreCase)))
          chain.ChainPolicy.ExtraStore.Add(certificate);
      }

      return chain.Build(signer)
          ? new(true, "署名を検証しました。", signer.Thumbprint)
          : new(false, string.Join("; ", chain.ChainStatus.Select(status => status.StatusInformation.Trim())), signer.Thumbprint);
    }
    catch (Exception exception) when (exception is CryptographicException or InvalidOperationException)
    {
      return new(false, $"署名検証に失敗しました: {exception.Message}");
    }
  }
}
