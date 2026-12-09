using Knit.Core.Paths;

namespace Knit.Core.Tests;

public class ExecutableLookupTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "knit-exe-" + Guid.NewGuid().ToString("N"));
    private readonly string _tool;

    public ExecutableLookupTests()
    {
        Directory.CreateDirectory(_dir);
        _tool = Path.Combine(_dir, OperatingSystem.IsWindows() ? "tool.cmd" : "tool");
        File.WriteAllText(_tool, "");
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(_tool, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best-effort cleanup */ }
    }

    [Fact]
    public void Absolute_path_entry_finds_the_program()
    {
        Assert.Equal(_tool, ExecutableLookup.Find("tool", _dir, ".EXE;.CMD"), ignoreCase: true);
    }

    [Fact]
    public void Relative_and_empty_path_entries_are_never_searched()
    {
        // Under the working directory: from another drive (temp on C:, checkout on D:) no relative path exists.
        var rel = "knit-exe-" + Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(rel);
        try
        {
            File.Copy(_tool, Path.Combine(rel, Path.GetFileName(_tool)));
            var sep = Path.PathSeparator;
            Assert.Null(ExecutableLookup.Find("tool", $".{sep}{sep}{rel}", ".EXE;.CMD"));
        }
        finally { Directory.Delete(rel, recursive: true); }
    }

    [Fact]
    public void A_name_with_a_separator_is_never_resolved_against_the_working_directory()
    {
        Assert.Null(ExecutableLookup.Find("./tool", _dir, ".EXE;.CMD"));
        Assert.Null(ExecutableLookup.Find(@"sub\tool", _dir, ".EXE;.CMD"));
    }

    [Fact]
    public void A_full_path_is_taken_as_is()
    {
        Assert.Equal(_tool, ExecutableLookup.Find(_tool, "", null));
    }

    [Fact]
    public void Unix_needs_the_execute_bit()
    {
        if (OperatingSystem.IsWindows()) return;
        File.SetUnixFileMode(_tool, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        Assert.Null(ExecutableLookup.Find("tool", _dir, null));
    }

    [Theory]
    [InlineData("vi", "vi", new string[0])]
    [InlineData("code --wait", "code", new[] { "--wait" })]
    [InlineData("  subl  -n  -w ", "subl", new[] { "-n", "-w" })]
    [InlineData("\"my editor\" --flag \"a b\"", "my editor", new[] { "--flag", "a b" })]
    public void Split_command_separates_program_and_arguments(string command, string program, string[] args)
    {
        var (p, a) = ExecutableLookup.SplitCommand(command);
        Assert.Equal(program, p);
        Assert.Equal(args, a);
    }
}
