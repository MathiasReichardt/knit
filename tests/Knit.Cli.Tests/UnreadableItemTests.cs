namespace Knit.Cli.Tests;

[Collection(nameof(CliCollection))]
public class UnreadableItemTests
{
    [Fact]
    public void An_item_that_does_not_parse_reports_why_instead_of_not_found()
    {
        using var root = new TempKnitRoot();
        Assert.Equal(0, root.Run("init", "--handle", "a", "--display", "A", "--non-interactive").ExitCode);
        Assert.Equal(0, root.Run("add", "task", "do the thing").ExitCode);
        var id = ItemFixtures.FirstItemId(root);
        var path = ItemFixtures.FirstItemFile(root);
        File.WriteAllText(path, File.ReadAllText(path).Replace("state: todo\n", "state: bogus\n"));

        var r = root.Run("show", id);
        // A long path wraps mid-token, so compare without whitespace.
        var stderr = string.Concat(r.Stderr.Where(c => !char.IsWhiteSpace(c)));

        Assert.NotEqual(0, r.ExitCode);
        Assert.Contains("unknownitemstate:bogus", stderr);
        Assert.Contains(Path.GetFileName(path), stderr);
        Assert.DoesNotContain("notfound", stderr);
    }
}
