using System.Text.RegularExpressions;

namespace ShomuJimuInstaller.Infrastructure.Logging;

public sealed partial class SecretRedactor
{
  private const string Mask = "********";
  private readonly HashSet<string> _knownSecrets = new(StringComparer.Ordinal);

  [GeneratedRegex(@"(?i)(password|passwd|pwd|secret|access[_-]?key|token)(\s*[=:]\s*)([^\s;,""']+)")]
  private static partial Regex KeyValuePattern();

  [GeneratedRegex(@"(?i)(Password|Pwd)(\s*=\s*)([^;]+)")]
  private static partial Regex ConnectionStringPattern();

  public void Register(string? secret)
  {
    if (!string.IsNullOrEmpty(secret) && secret.Length >= 3) _knownSecrets.Add(secret);
  }

  public string Redact(string? value)
  {
    if (string.IsNullOrEmpty(value)) return value ?? string.Empty;
    var redacted = KeyValuePattern().Replace(value, match => $"{match.Groups[1].Value}{match.Groups[2].Value}{Mask}");
    redacted = ConnectionStringPattern().Replace(redacted, match => $"{match.Groups[1].Value}{match.Groups[2].Value}{Mask}");
    foreach (var secret in _knownSecrets.OrderByDescending(item => item.Length))
      redacted = redacted.Replace(secret, Mask, StringComparison.Ordinal);
    return redacted;
  }
}
