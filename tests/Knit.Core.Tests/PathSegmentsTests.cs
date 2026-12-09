using Knit.Core.Paths;

namespace Knit.Core.Tests;

public class PathSegmentsTests
{
    [Theory]
    [InlineData("storage")]
    [InlineData("2026-04-15-retro")]
    [InlineData("v1.2")]
    public void IsName_accepts_a_single_name(string s) => Assert.True(PathSegments.IsName(s));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData("a/b")]
    [InlineData(@"a\b")]
    [InlineData(@"..\..\x")]
    [InlineData("/etc")]
    [InlineData("C:x")]
    [InlineData(@"C:\x")]
    [InlineData("a\0b")]
    [InlineData("milestones.")]
    [InlineData("foo ")]
    public void IsName_rejects_what_could_leave_the_directory(string? s) => Assert.False(PathSegments.IsName(s));

    [Theory]
    [InlineData("auth")]
    [InlineData("user-mgmt/auth")]
    public void IsRelPath_accepts_nested_names(string s) => Assert.True(PathSegments.IsRelPath(s));

    [Theory]
    [InlineData("")]
    [InlineData("/etc/x")]
    [InlineData("a/")]
    [InlineData("a//b")]
    [InlineData("a/../../x")]
    [InlineData(@"a/..\..\x")]
    [InlineData("C:/x")]
    public void IsRelPath_rejects_escapes(string s) => Assert.False(PathSegments.IsRelPath(s));

    [Theory]
    [InlineData("C:x", true)]
    [InlineData("c:/x", true)]
    [InlineData("docs/status.md", false)]
    [InlineData("1:x", false)]
    public void HasDriveLetter_is_the_same_on_every_os(string s, bool expected) =>
        Assert.Equal(expected, PathSegments.HasDriveLetter(s));
}
