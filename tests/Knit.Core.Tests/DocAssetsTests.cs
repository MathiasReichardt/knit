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

    // The old backtracking pattern took over half a minute on a line of unclosed links.
    [Fact(Timeout = 5000)]
    public async Task A_long_line_of_unclosed_links_is_scanned_in_linear_time()
    {
        await Task.Yield();
        Assert.Empty(DocAssets.SiblingTargets(string.Concat(Enumerable.Repeat("[](", 40_000))));
    }
}
