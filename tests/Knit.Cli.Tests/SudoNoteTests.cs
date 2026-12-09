namespace Knit.Cli.Tests;

public class SudoNoteTests
{
    [Theory]
    [InlineData(false, true, "alice", true)]
    [InlineData(false, true, null, false)]
    [InlineData(false, false, "alice", false)]
    [InlineData(true, true, "alice", false)]
    public void Only_root_via_sudo_on_unix_gets_the_ownership_note(bool windows, bool privileged, string? user, bool note) =>
        Assert.Equal(note, Program.SudoNote(windows, privileged, user) is not null);
}
