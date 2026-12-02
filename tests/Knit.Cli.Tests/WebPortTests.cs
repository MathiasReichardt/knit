using System.Net;
using System.Net.Sockets;

namespace Knit.Cli.Tests;

[Collection(nameof(CliCollection))]
public class WebPortTests
{
    [Fact]
    public void An_explicit_port_that_is_taken_fails_instead_of_moving()
    {
        using var root = new TempKnitRoot();
        Assert.Equal(0, root.Run("init", "--handle", "a", "--display", "A", "--non-interactive").ExitCode);
        var occupier = new TcpListener(IPAddress.Loopback, 0);
        occupier.Start();
        try
        {
            var port = ((IPEndPoint)occupier.LocalEndpoint).Port;

            var r = root.Run("web", "--port", port.ToString(), "--no-open");

            Assert.Equal(4, r.ExitCode);
            Assert.Contains($"port {port} is already in use", r.Stderr);
            Assert.DoesNotContain("listening", r.Stdout);
        }
        finally
        {
            occupier.Stop();
        }
    }

    [Theory]
    [InlineData("devbox:5174")]
    [InlineData("http://devbox")]
    [InlineData("*")]
    public void An_allowed_host_must_be_a_bare_name(string name)
    {
        using var root = new TempKnitRoot();
        Assert.Equal(0, root.Run("init", "--handle", "a", "--display", "A", "--non-interactive").ExitCode);

        var r = root.Run("web", "--allowed-host", name, "--no-open");

        Assert.NotEqual(0, r.ExitCode);
        Assert.Contains($"invalid --allowed-host '{name}'", r.Stderr);
        Assert.DoesNotContain("listening", r.Stdout);
    }

    [Theory]
    [InlineData(false, null, false, true)]
    [InlineData(false, "", false, true)]
    [InlineData(false, "Europe/London", false, false)]
    [InlineData(false, null, true, false)]
    [InlineData(true, null, false, false)]
    public void Only_a_unix_host_without_tz_or_localtime_gets_the_time_zone_hint(bool windows, string? tz, bool localtime, bool hint) =>
        Assert.Equal(hint, Knit.Cli.Commands.WebCommand.ZoneHint(windows, tz, localtime) is not null);
}
