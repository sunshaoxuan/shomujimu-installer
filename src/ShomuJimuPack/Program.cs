using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using ShomuJimuInstaller.Core.Models;
using ShomuJimuInstaller.Core.Validation;
using ShomuJimuInstaller.Infrastructure.Adapters;
using ShomuJimuInstaller.Infrastructure.Packages;
using ShomuJimuInstaller.Infrastructure.Security;

return await ShomuJimuPackProgram.RunAsync(args);

internal static class ShomuJimuPackProgram
{
  public static async Task<int> RunAsync(string[] args)
  {
    if (args.Length == 0 || args[0] is "help" or "--help" or "-h")
    {
      PrintHelp();
      return 0;
    }

    try
    {
      var options = ParseOptions(args.Skip(1).ToArray());
      return args[0] switch
      {
        "build-sign" => await BuildSignAsync(options),
        "import-initial" => await ImportAsync(options, PackageKind.Initial),
        "import-patch" => await ImportAsync(options, PackageKind.Patch),
        "verify" => await VerifyAsync(options),
        "inspect" => await InspectAsync(options),
        _ => throw new CliException($"不明なコマンドです: {args[0]}")
      };
    }
    catch (Exception exception) when (exception is CliException or ManifestValidationException or PackageVerificationException or JsonException
        or LegacyPackageInspectionException or IOException or UnauthorizedAccessException)
    {
      Console.Error.WriteLine($"ERROR: {exception.Message}");
      return 2;
    }
  }

  private static async Task<int> BuildSignAsync(Dictionary<string, string> options)
  {
    var source = Required(options, "source");
    var manifestPath = Required(options, "manifest");
    var output = Required(options, "output");
    using var certificate = LoadSigningCertificate(options);
    var template = PackageManifest.Parse(await File.ReadAllBytesAsync(manifestPath));
    var signature = new CmsSignatureService();
    var validator = new ManifestValidator();
    var manifest = await new PackageBuilder(signature, validator).BuildAndSignAsync(source, template, output, certificate);
    await VerifyBuiltPackageAsync(output, certificate, signature, validator);
    Console.WriteLine($"SIGNED: {output}");
    Console.WriteLine($"PACKAGE_ID: {manifest.PackageId}");
    Console.WriteLine($"RELEASE: {manifest.ReleaseSequence}");
    return 0;
  }

  private static async Task<int> ImportAsync(Dictionary<string, string> options, PackageKind expectedKind)
  {
    var legacySource = Path.GetFullPath(Required(options, "source"));
    var output = Path.GetFullPath(Required(options, "output"));
    var manifestPath = Path.GetFullPath(Required(options, "manifest"));
    var template = PackageManifest.Parse(await File.ReadAllBytesAsync(manifestPath));
    if (template.PackageKind != expectedKind)
      throw new CliException($"manifest.packageKind は {expectedKind} である必要があります。");
    var initialInspection = expectedKind == PackageKind.Initial ? LegacyPackageInspector.InspectInitial(legacySource) : null;
    var inspection = (object?)initialInspection ?? LegacyPackageInspector.InspectPatch(legacySource);

    var staging = Path.Combine(Path.GetDirectoryName(output)!, $".shomujimupack-import-{Guid.NewGuid():N}");
    try
    {
      var payload = Path.Combine(staging, "payload", "legacy");
      CopyDirectory(legacySource, payload);
      var evidence = Path.Combine(staging, "evidence");
      Directory.CreateDirectory(evidence);
      await File.WriteAllTextAsync(Path.Combine(evidence, "import.txt"),
          $"kind={expectedKind}{Environment.NewLine}source={legacySource}{Environment.NewLine}importedAt={DateTimeOffset.UtcNow:O}{Environment.NewLine}");
      await File.WriteAllTextAsync(Path.Combine(evidence, "legacy-inspection.json"),
          JsonSerializer.Serialize(inspection, new JsonSerializerOptions { WriteIndented = true }));
      if (initialInspection is not null)
      {
        var parametersPath = Path.GetFullPath(Required(options, "install-parameters"));
        var parameters = InitialInstallationParameters.Parse(await File.ReadAllBytesAsync(parametersPath));
        template = await InitialInstallationPackageAdapter.PrepareAsync(staging, initialInspection, parameters, template);
      }
      var adaptedManifestPath = Path.Combine(staging, "manifest.template.json");
      await File.WriteAllBytesAsync(adaptedManifestPath, template.ToJsonBytes());
      var forwarded = new Dictionary<string, string>(options, StringComparer.OrdinalIgnoreCase) { ["source"] = staging };
      forwarded["manifest"] = adaptedManifestPath;
      return await BuildSignAsync(forwarded);
    }
    finally
    {
      if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
    }
  }

  private static async Task<int> VerifyAsync(Dictionary<string, string> options)
  {
    var package = Required(options, "package");
    var trust = Required(options, "trust").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Select(X509CertificateLoader.LoadCertificateFromFile).ToList();
    try
    {
      var archive = new PackageArchive(new CmsSignatureService(), new ManifestValidator());
      var verified = await archive.VerifyAsync(package, trust);
      Console.WriteLine($"VALID: {verified.Manifest.PackageId} {verified.Manifest.DisplayVersion} signer={verified.SignerThumbprint}");
      return 0;
    }
    finally
    {
      foreach (var certificate in trust) certificate.Dispose();
    }
  }

  private static async Task<int> InspectAsync(Dictionary<string, string> options)
  {
    var package = Required(options, "package");
    await using var stream = new FileStream(package, FileMode.Open, FileAccess.Read, FileShare.Read);
    using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
    var entry = archive.GetEntry("manifest.json") ?? throw new CliException("manifest.json がありません。");
    await using var content = entry.Open();
    using var memory = new MemoryStream();
    await content.CopyToAsync(memory);
    var manifest = PackageManifest.Parse(memory.ToArray());
    Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(manifest, PackageManifest.JsonOptions));
    Console.Error.WriteLine("NOTICE: inspect は署名検証を行いません。verify を併用してください。");
    return 0;
  }

  private static X509Certificate2 LoadSigningCertificate(Dictionary<string, string> options)
  {
    var path = Required(options, "certificate");
    var password = options.TryGetValue("password-env", out var environmentVariable)
        ? Environment.GetEnvironmentVariable(environmentVariable)
        : null;
    return X509CertificateLoader.LoadPkcs12FromFile(path, password,
        X509KeyStorageFlags.EphemeralKeySet | X509KeyStorageFlags.Exportable);
  }

  private static async Task VerifyBuiltPackageAsync(
      string output,
      X509Certificate2 certificate,
      CmsSignatureService signature,
      ManifestValidator validator)
  {
    using var publicCertificate = X509CertificateLoader.LoadCertificate(certificate.Export(X509ContentType.Cert));
    await new PackageArchive(signature, validator).VerifyAsync(output, [publicCertificate]);
  }

  private static Dictionary<string, string> ParseOptions(string[] args)
  {
    var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    for (var index = 0; index < args.Length; index += 2)
    {
      if (!args[index].StartsWith("--", StringComparison.Ordinal) || index + 1 >= args.Length)
        throw new CliException($"オプション形式が不正です: {args[index]}");
      result[args[index][2..]] = args[index + 1];
    }
    return result;
  }

  private static string Required(IReadOnlyDictionary<string, string> options, string name) =>
      options.TryGetValue(name, out var value) && !string.IsNullOrWhiteSpace(value)
          ? value
          : throw new CliException($"--{name} が必要です。");

  private static void CopyDirectory(string source, string destination)
  {
    if (!Directory.Exists(source)) throw new CliException($"source がありません: {source}");
    Directory.CreateDirectory(destination);
    foreach (var directory in Directory.EnumerateDirectories(source, "*", SearchOption.AllDirectories))
      Directory.CreateDirectory(Path.Combine(destination, Path.GetRelativePath(source, directory)));
    foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
    {
      var target = Path.Combine(destination, Path.GetRelativePath(source, file));
      Directory.CreateDirectory(Path.GetDirectoryName(target)!);
      File.Copy(file, target, overwrite: true);
    }
  }

  private static void PrintHelp()
  {
    Console.WriteLine($"パッケージツール {typeof(ShomuJimuPackProgram).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion}");
    Console.WriteLine("""
            庶務事務パッケージツール

            build-sign     --source <payload-root> --manifest <manifest.json> --output <file.sjpkg> --certificate <signing.pfx> [--password-env <ENV>]
            import-initial --source <legacy-root>  --manifest <manifest.json> --install-parameters <initial-install-parameters.json> --output <file.sjpkg> --certificate <signing.pfx> [--password-env <ENV>]
            import-patch   --source <legacy-root>  --manifest <manifest.json> --output <file.sjpkg> --certificate <signing.pfx> [--password-env <ENV>]
            verify         --package <file.sjpkg> --trust <root1.cer;root2.cer>
            inspect        --package <file.sjpkg>
            """);
  }

  private sealed class CliException(string message) : Exception(message);
}
