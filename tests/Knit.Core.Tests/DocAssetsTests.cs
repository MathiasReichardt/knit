using Knit.Core.DocFolders;

namespace Knit.Core.Tests;

public class DocAssetsTests
{
    [Fact]
    public void Sibling_targets_are_the_linked_files_beside_the_doc()
    {
        const string body = "![d](diagram.svg) [spec](./spec.pdf \"t\") [doc](other.md) [x](../up.png) [w](https://a.b/c.png)";
        Assert.Equal(["diagram.svg", "spec.pdf"], DocAssets.SiblingTargets(body));
    }

    [Theory]
    [InlineData("[d](entry.md.)")]
    [InlineData("[d](entry.md%20)")]
    [InlineData("[d](entry.MD.%20.)")]
    public void A_doc_link_with_trailing_dots_or_spaces_is_not_an_asset(string body) =>
        Assert.Empty(DocAssets.SiblingTargets(body));

    [Fact]
    public void A_move_between_folders_that_differ_only_in_case_carries_the_assets_on_linux()
    {
        if (!OperatingSystem.IsLinux()) return;
        var dir = Path.Combine(Path.GetTempPath(), "knit-assets-" + Guid.NewGuid().ToString("N"));
        try
        {
            var oldDoc = Path.Combine(Directory.CreateDirectory(Path.Combine(dir, "Foo")).FullName, "doc.md");
            File.WriteAllText(Path.Combine(dir, "Foo", "d.svg"), "<svg/>");
            var newDoc = Path.Combine(Directory.CreateDirectory(Path.Combine(dir, "foo")).FullName, "doc.md");
            File.WriteAllText(newDoc, "![d](d.svg)");

            var moves = DocAssets.Carry(oldDoc, newDoc);

            Assert.Single(moves);
            Assert.True(File.Exists(Path.Combine(dir, "foo", "d.svg")));
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    // The old backtracking pattern took over half a minute on a line of unclosed links.
    [Fact(Timeout = 5000)]
    public async Task A_long_line_of_unclosed_links_is_scanned_in_linear_time()
    {
        await Task.Yield();
        Assert.Empty(DocAssets.SiblingTargets(string.Concat(Enumerable.Repeat("[](", 40_000))));
    }
}
