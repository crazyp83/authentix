using Authentix.Core.Common;

namespace Authentix.Core.Tests;

public sealed class TagVersionTests
{
    [Theory]
    [InlineData("v6.0", "6.0")]
    [InlineData("dosbox-x-v2026.12.01", "2026.12.01")]
    [InlineData("1.0.0", "1.0.0")]
    [InlineData("v6.0-beta", "6.0-beta")]
    [InlineData("a/../b", "a_.._b")]
    public void Makes_folder_names(string tag, string expected) => Assert.Equal(expected, TagVersion.ToFolderName(tag));

    [Theory]
    [InlineData("v3.7", "v3.7.1")]
    [InlineData("v5.3", "v6.0")]
    [InlineData("v6.0-beta", "v6.0")]
    [InlineData("v6.0-pre1", "v6.0-pre2")]
    public void Orders_versions(string older, string newer) =>
        Assert.True(TagVersion.TryParse(older)!.CompareTo(TagVersion.TryParse(newer)) < 0);

    [Fact]
    public void Treats_missing_parts_as_zero() =>
        Assert.Equal(0, TagVersion.TryParse("v6.0")!.CompareTo(TagVersion.TryParse("v6.0.0")));

    [Theory]
    [InlineData("20220701")]
    [InlineData("moved")]
    [InlineData(null)]
    public void Ignores_tags_without_a_version(string? tag) => Assert.Null(TagVersion.TryParse(tag));
}
