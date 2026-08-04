using System.Globalization;
using System.Text.RegularExpressions;

namespace PhrInstaller.Core.Models;

public readonly partial record struct SemVersion(int Major, int Minor, int Patch, string? PreRelease = null)
    : IComparable<SemVersion>
{
    [GeneratedRegex(@"^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)(?:-([0-9A-Za-z.-]+))?(?:\+[0-9A-Za-z.-]+)?$")]
    private static partial Regex Pattern();

    public static bool TryParse(string? value, out SemVersion version)
    {
        version = default;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var match = Pattern().Match(value);
        if (!match.Success)
        {
            return false;
        }

        version = new SemVersion(
            int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture),
            int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture),
            int.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture),
            match.Groups[4].Success ? match.Groups[4].Value : null);
        return true;
    }

    public static SemVersion Parse(string value) => TryParse(value, out var parsed)
        ? parsed
        : throw new FormatException($"SemVer 形式ではありません: {value}");

    public int CompareTo(SemVersion other)
    {
        var numeric = Major.CompareTo(other.Major);
        if (numeric == 0) numeric = Minor.CompareTo(other.Minor);
        if (numeric == 0) numeric = Patch.CompareTo(other.Patch);
        if (numeric != 0) return numeric;

        if (PreRelease is null && other.PreRelease is null) return 0;
        if (PreRelease is null) return 1;
        if (other.PreRelease is null) return -1;
        return ComparePreRelease(PreRelease, other.PreRelease);
    }

    private static int ComparePreRelease(string left, string right)
    {
        var leftParts = left.Split('.');
        var rightParts = right.Split('.');
        for (var index = 0; index < Math.Max(leftParts.Length, rightParts.Length); index++)
        {
            if (index >= leftParts.Length) return -1;
            if (index >= rightParts.Length) return 1;
            var leftNumber = int.TryParse(leftParts[index], out var ln);
            var rightNumber = int.TryParse(rightParts[index], out var rn);
            var comparison = leftNumber && rightNumber
                ? ln.CompareTo(rn)
                : leftNumber
                    ? -1
                    : rightNumber
                        ? 1
                        : string.CompareOrdinal(leftParts[index], rightParts[index]);
            if (comparison != 0) return comparison;
        }

        return 0;
    }

    public override string ToString() => PreRelease is null
        ? $"{Major}.{Minor}.{Patch}"
        : $"{Major}.{Minor}.{Patch}-{PreRelease}";
}

public readonly record struct ReleaseSequence(int Year, int Month, int Day, int Revision)
    : IComparable<ReleaseSequence>
{
    public static bool TryParse(string? value, out ReleaseSequence sequence)
    {
        sequence = default;
        if (string.IsNullOrWhiteSpace(value)) return false;
        var parts = value.Split('.');
        if (parts.Length != 4 || parts.Any(part => !int.TryParse(part, out _))) return false;
        sequence = new ReleaseSequence(
            int.Parse(parts[0], CultureInfo.InvariantCulture),
            int.Parse(parts[1], CultureInfo.InvariantCulture),
            int.Parse(parts[2], CultureInfo.InvariantCulture),
            int.Parse(parts[3], CultureInfo.InvariantCulture));
        return sequence.Year is >= 2000 and <= 9999
            && sequence.Month is >= 1 and <= 12
            && sequence.Day >= 1
            && sequence.Day <= DateTime.DaysInMonth(sequence.Year, sequence.Month)
            && sequence.Revision >= 0;
    }

    public static ReleaseSequence Parse(string value) => TryParse(value, out var parsed)
        ? parsed
        : throw new FormatException($"releaseSequence 形式ではありません: {value}");

    public int CompareTo(ReleaseSequence other)
    {
        var result = Year.CompareTo(other.Year);
        if (result == 0) result = Month.CompareTo(other.Month);
        if (result == 0) result = Day.CompareTo(other.Day);
        if (result == 0) result = Revision.CompareTo(other.Revision);
        return result;
    }

    public override string ToString() => $"{Year:D4}.{Month:D2}.{Day:D2}.{Revision}";
}

