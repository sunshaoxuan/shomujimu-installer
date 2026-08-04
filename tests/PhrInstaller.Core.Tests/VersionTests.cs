using PhrInstaller.Core.Models;

namespace PhrInstaller.Core.Tests;

public sealed class VersionTests
{
    [Theory]
    [InlineData("1.5.0", "1.5.1", -1)]
    [InlineData("1.5.0-rc.1", "1.5.0", -1)]
    [InlineData("1.5.0+20260626", "1.5.0+20260726", 0)]
    public void SemVersion_UsesSemVerPrecedence(string left, string right, int expectedSign)
    {
        var comparison = Math.Sign(SemVersion.Parse(left).CompareTo(SemVersion.Parse(right)));
        Assert.Equal(expectedSign, comparison);
    }

    [Theory]
    [InlineData("2026.06.26.0", "2026.07.26.0", -1)]
    [InlineData("2026.07.26.0", "2026.07.26.1", -1)]
    [InlineData("2026.02.30.0", "2026.03.01.0", 99)]
    public void ReleaseSequence_IsCalendarAware(string left, string right, int expectedSign)
    {
        if (expectedSign == 99)
        {
            Assert.False(ReleaseSequence.TryParse(left, out _));
            return;
        }

        Assert.Equal(expectedSign, Math.Sign(ReleaseSequence.Parse(left).CompareTo(ReleaseSequence.Parse(right))));
    }
}

