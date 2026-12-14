using Xunit;

namespace AirCombat.Core.Tests;

/// <summary>
/// E4's versioning seam: the repo-wide version (<c>Directory.Build.props</c>'s
/// <c>&lt;Version&gt;</c>) surfaced to both front-ends through <see cref="BuildInfo"/>.
/// These pin the version's <i>shape</i>, not its value - the value moves when a release
/// is cut; the shape (a semantic version with no source-revision suffix) is the contract
/// the terminal's <c>--version</c>, the web HUD, and the tag workflow all rely on.
/// </summary>
public class BuildInfoTests
{
    [Fact]
    public void Version_Is_Semver_Shaped()
    {
        Assert.False(string.IsNullOrWhiteSpace(BuildInfo.Version));
        Assert.Matches(@"^\d+\.\d+\.\d+", BuildInfo.Version);
    }

    [Fact]
    public void Version_Carries_No_SourceRevision_Suffix()
    {
        // A SourceLink-style "+<sha>" suffix is stripped for display: whatever the
        // build stamps, the surfaced version is the semantic version.
        Assert.DoesNotContain("+", BuildInfo.Version);
    }
}