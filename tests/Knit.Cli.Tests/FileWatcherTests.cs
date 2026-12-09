using System.Diagnostics;
using Knit.Core.Config;
using Knit.WebApi;
using Knit.WebApi.Contracts;
using Knit.WebApi.Services;
using Microsoft.Extensions.Logging.Abstractions;

namespace Knit.Cli.Tests;

/// <summary>Live updates from a real watch on <c>.knit/</c>.</summary>
public class FileWatcherTests : IDisposable
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"knit-watch-{Guid.NewGuid():N}");
    private readonly string _root;

    public FileWatcherTests()
    {
        var real = Path.Combine(_dir, "real");
        CreateKnit(real);
        _root = real;
        // macOS already reports events under /private/var for a temp root in /var;
        // a symlinked root shows the same on every Unix.
        if (!OperatingSystem.IsWindows())
        {
            _root = Path.Combine(_dir, "link");
            Directory.CreateSymbolicLink(_root, real);
        }
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { }
    }

    [Fact]
    public async Task An_edit_under_a_symlinked_root_is_pushed()
    {
        using var watcher = Watcher();
        await watcher.StartAsync(CancellationToken.None);
        using var _ = watcher.Subscribe(out var reader);

        File.WriteAllText(Path.Combine(_root, ".knit", "kb", "docs", "layout.md"), "# Layout\n");

        Assert.True(await Until(reader, e => e is { Kind: "kb", Id: "docs/layout" }), "no kb event");
    }

    [Fact]
    public async Task A_deleted_and_recreated_knit_folder_is_watched_again()
    {
        using var watcher = Watcher();
        await watcher.StartAsync(CancellationToken.None);
        using var _ = watcher.Subscribe(out var reader);
        Assert.Equal("on", watcher.Status.State);

        var knit = Path.Combine(_root, ".knit");
        Directory.Delete(knit, recursive: true);
        Assert.True(await Until(reader, e => e == FileWatcher.Resync), "no resync on loss");
        Assert.True(await Eventually(() => watcher.Status.State == "unavailable"), watcher.Status.ToString());

        // Windows holds a deleted folder until the dead watch lets go of it.
        Assert.True(await Eventually(() =>
        {
            try { CreateKnit(Path.Combine(_dir, "real")); return true; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
        }), "could not recreate .knit/");
        Assert.True(await Eventually(() => watcher.Status.State == "on"), watcher.Status.ToString());

        File.WriteAllText(Path.Combine(knit, "kb", "docs", "layout.md"), "# Layout\n");
        Assert.True(await Until(reader, e => e is { Kind: "kb", Id: "docs/layout" }), "no kb event after revival");
    }

    [Fact]
    public async Task A_missing_knit_folder_reports_unavailable()
    {
        Directory.Delete(Path.Combine(_root, ".knit"), recursive: true);
        using var watcher = Watcher();
        await watcher.StartAsync(CancellationToken.None);

        Assert.Equal(new LiveUpdatesDto("unavailable", ".knit/ is missing."), watcher.Status);
    }

    [Theory]
    [InlineData(DriveType.Network, "nfs", true)]
    [InlineData(DriveType.Network, "unknownfs", true)]
    [InlineData(DriveType.Fixed, "9p", true)]
    [InlineData(DriveType.Fixed, "drvfs", true)]
    [InlineData(DriveType.Fixed, "fuse.sshfs", true)]
    [InlineData(DriveType.Fixed, "ext4", false)]
    [InlineData(DriveType.Fixed, "NTFS", false)]
    [InlineData(DriveType.Fixed, "apfs", false)]
    public void Network_and_vm_shared_volumes_are_remote(DriveType type, string format, bool remote) =>
        Assert.Equal(remote, RemoteVolume.Describe(type, format) is not null);

    [Fact]
    public void The_temp_folder_is_local() => Assert.Null(RemoteVolume.Describe(_root));

    private FileWatcher Watcher() => new(new WebApiOptions { RootPath = _root }, NullLogger<FileWatcher>.Instance)
    {
        HealthInterval = TimeSpan.FromMilliseconds(100),
        ReviveMin = TimeSpan.FromMilliseconds(100),
        ReviveMax = TimeSpan.FromMilliseconds(400),
    };

    private static void CreateKnit(string root)
    {
        var knit = Path.Combine(root, ".knit");
        Directory.CreateDirectory(Path.Combine(knit, "items"));
        Directory.CreateDirectory(Path.Combine(knit, "kb", "docs"));
        ConfigLoader.Save(knit, new KnitConfig { Handle = "ci", Display = "CI" });
    }

    private static async Task<bool> Until(System.Threading.Channels.ChannelReader<EventDto> reader, Func<EventDto, bool> match)
    {
        using var cts = new CancellationTokenSource(Patience);
        try
        {
            while (await reader.WaitToReadAsync(cts.Token))
                while (reader.TryRead(out var evt))
                    if (match(evt)) return true;
        }
        catch (OperationCanceledException) { }
        return false;
    }

    private static async Task<bool> Eventually(Func<bool> condition)
    {
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed < Patience)
        {
            if (condition()) return true;
            await Task.Delay(50);
        }
        return false;
    }
}
