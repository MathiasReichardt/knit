using System.Collections.Concurrent;
using System.Threading.Channels;
using Knit.Core.Config;
using Knit.Core.Discovery;
using Knit.Core.Frontmatter;
using Knit.Core.IO;
using Knit.Core.Paths;
using Knit.Core.Refs;
using Knit.Data;
using Knit.WebApi.Contracts;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Knit.WebApi.Services;

/// <summary>
/// Watches <c>.knit/</c> (excluding <c>.cache/</c>) and emits
/// burst-windowed <see cref="EventDto"/>s. SSE handlers subscribe via
/// <see cref="Subscribe"/>; the watcher fans out to every active reader.
/// Also watches the knit repo's git <c>HEAD</c>, so the header's branch
/// follows a <c>git checkout</c> without the SPA polling for it, and the
/// user's conventions file beside the user-level config.
/// </summary>
public sealed class FileWatcher : IHostedService, IDisposable
{
    private readonly string _root;
    private readonly string? _gitDir;
    private readonly ILogger<FileWatcher> _logger;
    private readonly ItemCache? _cache;
    private FileSystemWatcher? _fsw;
    private FileSystemWatcher? _headFsw;
    private FileSystemWatcher? _userFsw;
    private readonly object _gate = new();
    private readonly Dictionary<(string Kind, string Id), string> _pending = new();
    private System.Threading.Timer? _flush;
    private static readonly TimeSpan BurstWindow = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan MaxLatency = TimeSpan.FromSeconds(1);
    private long _burstStart;
    private readonly ConcurrentDictionary<Guid, Subscriber> _subscribers = new();
    private readonly string _knitDir;
    // macOS reports events under the resolved path (/private/var for /var);
    // set whenever the .knit/ watch starts.
    private string? _knitDirResolved;
    private readonly object _lifecycle = new();
    private bool _disposed;
    private System.Threading.Timer? _health;
    private System.Threading.Timer? _revive;
    private TimeSpan _reviveDelay;
    private string? _remote;
    private string? _lostReason;

    public static readonly EventDto Resync = new("resync", "all", "resync");

    /// <summary>How often the watched <c>.knit/</c> is checked for still being there.</summary>
    public TimeSpan HealthInterval { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>The first wait before a lost watch is started again; it doubles up to <see cref="ReviveMax"/>.</summary>
    public TimeSpan ReviveMin { get; init; } = TimeSpan.FromSeconds(1);

    public TimeSpan ReviveMax { get; init; } = TimeSpan.FromSeconds(30);

    public FileWatcher(WebApiOptions options, ILogger<FileWatcher> logger)
    {
        _root = options.RootPath;
        _knitDir = RepoDiscovery.KnitDir(_root);
        _gitDir = GitHead.CheckoutFor(options.RootPath, options.GitRoot) is { } checkout ? GitWorktree.GitDir(checkout) : null;
        _logger = logger;
        _cache = options.ItemCache;
    }

    /// <summary>Whether live updates reach the SPA: on, unreliable (a network volume) or unavailable.</summary>
    public LiveUpdatesDto Status
    {
        get
        {
            lock (_lifecycle)
            {
                if (_fsw is null) return new LiveUpdatesDto("unavailable", _lostReason);
                return _remote is null
                    ? new LiveUpdatesDto("on", null)
                    : new LiveUpdatesDto("unreliable", $".knit/ is on {_remote}: edits made from another machine may not show until you reload.");
            }
        }
    }

    public Task StartAsync(CancellationToken ct)
    {
        _reviveDelay = ReviveMin;
        if (!StartKnitWatch(quiet: false)) ScheduleRevive();
        _health = new System.Threading.Timer(_ => CheckHealth(), null, HealthInterval, HealthInterval);
        WatchHead();
        WatchUserConventions();
        return Task.CompletedTask;
    }

    private bool StartKnitWatch(bool quiet)
    {
        if (!Directory.Exists(_knitDir))
        {
            if (!quiet) _logger.LogWarning("FileWatcher: .knit/ missing at {Path}; live updates start once it exists", _knitDir);
            lock (_lifecycle) _lostReason = ".knit/ is missing.";
            return false;
        }

        FileSystemWatcher? fsw = new FileSystemWatcher(_knitDir)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite,
            // The maximum: a git checkout or a burst of CLI writes overflows the 8 KB default.
            InternalBufferSize = 64 * 1024,
        };
        var self = fsw;
        fsw.Error += (_, e) => OnKnitWatchError(self, e.GetException());
        fsw.Created += (_, e) => OnFsEvent("created", e.FullPath);
        fsw.Changed += (_, e) => OnFsEvent("changed", e.FullPath);
        fsw.Deleted += (_, e) => OnFsEvent("deleted", e.FullPath);
        fsw.Renamed += (_, e) =>
        {
            // An atomic write renames its temp over the target: a change, not a delete + create.
            if (AtomicFile.IsTemp(e.OldFullPath))
            {
                OnFsEvent("changed", e.FullPath);
                return;
            }
            OnFsEvent("deleted", e.OldFullPath);
            OnFsEvent("created", e.FullPath);
        };
        _knitDirResolved = PathIdentity.Canonical(_knitDir).Path;
        if (!TryEnable(ref fsw, _knitDir, quiet, out var reason))
        {
            lock (_lifecycle) _lostReason = reason;
            return false;
        }
        var remote = RemoteVolume.Describe(_knitDir);
        lock (_lifecycle)
        {
            if (_disposed)
            {
                fsw!.Dispose();
                return false;
            }
            _fsw = fsw;
            _remote = remote;
            _lostReason = null;
        }
        _logger.LogInformation("FileWatcher watching {Path}", _knitDir);
        if (remote is not null && !quiet)
            _logger.LogWarning("{Path} is on {Volume}: live updates may miss edits made from another machine; reload to refresh.",
                _knitDir, remote);
        return true;
    }

    // A watch that failed for good (its folder deleted, a share dropped) raises
    // nothing more; it is replaced, and the resync covers the gap. An overflow
    // leaves the watch running.
    private void OnKnitWatchError(FileSystemWatcher source, Exception ex)
    {
        OnWatcherError(ex);
        if (ex is not InternalBufferOverflowException) Lose(source, ex.Message);
    }

    // Some platforms drop a watch on a deleted folder without an error.
    private void CheckHealth()
    {
        FileSystemWatcher? current;
        lock (_lifecycle) current = _fsw;
        if (current is not null && !Directory.Exists(_knitDir)) Lose(current, ".knit/ disappeared");
    }

    private void Lose(FileSystemWatcher source, string reason)
    {
        lock (_lifecycle)
        {
            if (_disposed || !ReferenceEquals(_fsw, source)) return;
            _fsw = null;
            _lostReason = $"The watch on .knit/ stopped ({reason}).";
            _reviveDelay = ReviveMin;
        }
        _logger.LogWarning("Live updates lost for {Path}: {Reason}; retrying", _knitDir, reason);
        ThreadPool.QueueUserWorkItem(_ => source.Dispose());
        BroadcastResync();
        ScheduleRevive();
    }

    private void ScheduleRevive()
    {
        lock (_lifecycle)
        {
            if (_disposed) return;
            _revive ??= new System.Threading.Timer(_ => Revive(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            _revive.Change(_reviveDelay, Timeout.InfiniteTimeSpan);
            _reviveDelay = TimeSpan.FromTicks(Math.Min(ReviveMax.Ticks, _reviveDelay.Ticks * 2));
        }
    }

    private void Revive()
    {
        lock (_lifecycle)
            if (_disposed || _fsw is not null) return;
        if (!StartKnitWatch(quiet: true))
        {
            ScheduleRevive();
            return;
        }
        _logger.LogInformation("Live updates back on for {Path}", _knitDir);
        BroadcastResync();
    }

    // Linux refuses a watch past fs.inotify.max_user_instances (default 128,
    // often used up by IDEs). Without live updates the server still answers
    // correctly — every read checks the files — so it must not stop the start.
    private bool TryEnable(ref FileSystemWatcher? watcher, string path, bool quiet, out string? reason)
    {
        try
        {
            watcher!.EnableRaisingEvents = true;
            reason = null;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (!quiet)
                _logger.LogWarning("Live updates off for {Path}: {Reason}. Views refresh on reload; on Linux, raise fs.inotify.max_user_instances.",
                    path, ex.Message);
            reason = $"Watching .knit/ failed: {ex.Message}";
            watcher!.Dispose();
            watcher = null;
            return false;
        }
    }

    // Absent until someone writes it; the SPA's own write refreshes the view
    // without this, so a folder created later goes unwatched until a restart.
    private void WatchUserConventions()
    {
        var dir = UserPaths.ConfigDir;
        if (!Directory.Exists(dir)) return;
        _userFsw = new FileSystemWatcher(dir)
        {
            IncludeSubdirectories = false,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite,
        };
        FileSystemEventHandler onChange = (_, e) => OnUserEvent(e.FullPath);
        _userFsw.Created += onChange;
        _userFsw.Changed += onChange;
        _userFsw.Deleted += onChange;
        _userFsw.Renamed += (_, e) => OnUserEvent(e.FullPath);
        _userFsw.Error += (_, e) => OnWatcherError(e.GetException());
        TryEnable(ref _userFsw, dir, quiet: false, out _);
    }

    private void OnUserEvent(string fullPath)
    {
        if (Path.GetFileName(fullPath) == Conventions.FileName) Enqueue("conventions", "user", "changed");
    }

    // The git directory, not the file: git writes HEAD.lock and renames it
    // over HEAD, which a watch on HEAD itself would miss.
    private void WatchHead()
    {
        if (_gitDir is null || !Directory.Exists(_gitDir)) return;
        _headFsw = new FileSystemWatcher(_gitDir)
        {
            IncludeSubdirectories = false,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite,
        };
        FileSystemEventHandler onChange = (_, e) => OnHeadEvent(e.FullPath);
        _headFsw.Created += onChange;
        _headFsw.Changed += onChange;
        _headFsw.Renamed += (_, e) => OnHeadEvent(e.FullPath);
        _headFsw.Error += (_, e) => OnWatcherError(e.GetException());
        TryEnable(ref _headFsw, _gitDir, quiet: false, out _);
    }

    private void OnHeadEvent(string fullPath)
    {
        if (Path.GetFileName(fullPath) == "HEAD") Enqueue("git", "head", "changed");
    }

    public Task StopAsync(CancellationToken ct)
    {
        Dispose();
        return Task.CompletedTask;
    }

    public void Dispose()
    {
        FileSystemWatcher? fsw;
        lock (_lifecycle)
        {
            _disposed = true;
            fsw = _fsw;
            _fsw = null;
        }
        _health?.Dispose();
        _health = null;
        _revive?.Dispose();
        _revive = null;
        fsw?.Dispose();
        _headFsw?.Dispose();
        _headFsw = null;
        _userFsw?.Dispose();
        _userFsw = null;
        _flush?.Dispose();
        _flush = null;
    }

    public IDisposable Subscribe(out ChannelReader<EventDto> reader)
    {
        var subscriber = new Subscriber();
        var id = Guid.NewGuid();
        _subscribers[id] = subscriber;
        reader = subscriber;
        return new Subscription(this, id);
    }

    private sealed class Subscription(FileWatcher owner, Guid id) : IDisposable
    {
        public void Dispose()
        {
            if (owner._subscribers.TryRemove(id, out var sub))
                sub.Complete();
        }
    }

    /// <summary>
    /// One reader's queue. Bounded, so a stalled client can't grow memory:
    /// past the cap events are dropped, and once the reader has drained what
    /// was queued it gets one <see cref="Resync"/> covering them.
    /// </summary>
    private sealed class Subscriber : ChannelReader<EventDto>
    {
        private const int Capacity = 1024;
        private readonly Channel<EventDto> _queue = Channel.CreateBounded<EventDto>(new BoundedChannelOptions(Capacity)
        {
            SingleReader = true,
            SingleWriter = false,
            FullMode = BoundedChannelFullMode.Wait,
        });
        private int _overflowed;

        public void Send(EventDto evt)
        {
            if (!_queue.Writer.TryWrite(evt)) Volatile.Write(ref _overflowed, 1);
        }

        public void Complete() => _queue.Writer.TryComplete();

        public override bool TryRead(out EventDto item)
        {
            if (_queue.Reader.TryRead(out item!)) return true;
            if (Interlocked.Exchange(ref _overflowed, 0) == 0) return false;
            item = Resync;
            return true;
        }

        public override ValueTask<bool> WaitToReadAsync(CancellationToken ct = default) =>
            Volatile.Read(ref _overflowed) == 1 ? ValueTask.FromResult(true) : _queue.Reader.WaitToReadAsync(ct);
    }

    /// <summary>
    /// The watcher lost events (buffer overflow) or failed: subscribers can't
    /// know what changed, so they get one <see cref="Resync"/> event and refetch
    /// everything. Pending events are dropped; the resync covers them. The item
    /// cache is dropped too: a burst like a checkout is rebuilt once, from the files.
    /// A watch that stopped for good is started again by <see cref="OnKnitWatchError"/>.
    /// </summary>
    public void OnWatcherError(Exception ex)
    {
        _logger.LogWarning(ex, "FileWatcher lost events; sending a resync");
        BroadcastResync();
    }

    private void BroadcastResync()
    {
        _cache?.Drop();
        lock (_gate) _pending.Clear();
        foreach (var sub in _subscribers.Values)
            sub.Send(Resync);
    }

    private void OnFsEvent(string op, string fullPath)
    {
        if (Classify(fullPath) is { } classified) Enqueue(classified.Kind, classified.Id, op);
    }

    private void Enqueue(string kind, string id, string op)
    {
        var key = (kind, id);
        lock (_gate)
        {
            var now = Environment.TickCount64;
            if (_pending.Count == 0) _burstStart = now;
            // Last-op-wins inside the burst window. created > changed; deleted overrides everything.
            if (_pending.TryGetValue(key, out var existing))
            {
                if (existing == "deleted") return;
                if (op == "deleted") _pending[key] = "deleted";
                else if (existing != "created") _pending[key] = op;
            }
            else _pending[key] = op;

            // Each event restarts the window, but a constant stream (a sync client, an agent) must not
            // hold the flush back forever: it fires at the latest MaxLatency after the burst began.
            var due = TimeSpan.FromMilliseconds(Math.Clamp(_burstStart + (long)MaxLatency.TotalMilliseconds - now,
                0, (long)BurstWindow.TotalMilliseconds));
            _flush ??= new System.Threading.Timer(_ => Flush(), null, due, Timeout.InfiniteTimeSpan);
            _flush.Change(due, Timeout.InfiniteTimeSpan);
        }
    }

    private void Flush()
    {
        List<KeyValuePair<(string Kind, string Id), string>> pending;
        lock (_gate)
        {
            pending = _pending.ToList();
            _pending.Clear();
        }
        // An editor's save-via-rename (vim, JetBrains) deletes the file and puts a new one in its
        // place; "deleted" wins inside the burst, so ask the disk whether it is still there.
        var events = pending.Select(kv => new EventDto(kv.Key.Kind, kv.Key.Id,
            kv.Value == "deleted" && StillThere(kv.Key.Kind, kv.Key.Id) ? "changed" : kv.Value)).ToList();
        foreach (var evt in events)
            foreach (var sub in _subscribers.Values)
                sub.Send(evt);
    }

    private bool StillThere(string kind, string id)
    {
        var knitDir = RepoDiscovery.KnitDir(_root);
        try
        {
            if (kind == "item") return ItemLayout.FindFile(RepoDiscovery.ItemsDir(_root), id) is not null;
            var dir = kind switch
            {
                "kb" => "kb",
                "design" => "designs",
                "projects" => Knit.Core.Projects.ProjectsLayout.ProjectsDirName,
                _ => null,
            };
            if (dir is null) return false;
            var path = Path.Combine(knitDir, dir, id);
            return File.Exists(path + ".md") || Directory.Exists(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or AmbiguousRefException)
        {
            return false;
        }
    }

    /// <summary>
    /// Map a filesystem path under <c>.knit/</c> to a logical resource
    /// (<c>(kind, id)</c>). Returns null for paths inside
    /// <c>.cache/</c> or anything we don't surface yet.
    /// </summary>
    public (string Kind, string Id)? Classify(string fullPath)
    {
        var rel = Path.GetRelativePath(_knitDir, fullPath).Replace('\\', '/');
        if (rel.StartsWith("..", StringComparison.Ordinal) && _knitDirResolved is { } resolved)
            rel = Path.GetRelativePath(resolved, fullPath).Replace('\\', '/');
        if (rel.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(rel)) return null;
        if (AtomicFile.IsTemp(fullPath)) return null;
        if (rel.StartsWith(".cache/", StringComparison.Ordinal) || rel == ".cache") return null;

        if (rel.Equals(ConfigLoader.FileName, StringComparison.Ordinal)
            || rel.Equals(ConfigLoader.LocalFileName, StringComparison.Ordinal))
            return ("config", "config");
        if (rel.Equals(Knit.Core.Slates.SlateRegistry.FileName, StringComparison.Ordinal))
            return ("slates", "slates");
        if (rel.Equals(Conventions.FileName, StringComparison.Ordinal))
            return ("conventions", "repo");

        var segs = rel.Split('/');
        if (segs.Length == 0) return null;

        if (segs[0].Equals(BucketFolders.Items, StringComparison.Ordinal) && segs.Length >= 2)
        {
            var id = LinkPath.IdFromFolderName(segs[1]);
            return id is null ? null : ("item", id);
        }
        if (segs[0].Equals("kb", StringComparison.Ordinal) && segs.Length >= 2)
        {
            // KB ids are bucket/slug; strip .md if present and join.
            var tail = string.Join('/', segs.Skip(1));
            if (tail.EndsWith(".md", StringComparison.OrdinalIgnoreCase)) tail = tail[..^3];
            return ("kb", tail);
        }
        if (segs[0].Equals("designs", StringComparison.Ordinal) && segs.Length >= 2)
        {
            var tail = string.Join('/', segs.Skip(1));
            if (tail.EndsWith(".md", StringComparison.OrdinalIgnoreCase)) tail = tail[..^3];
            return ("design", tail);
        }
        if (segs[0].Equals(Knit.Core.Projects.ProjectsLayout.ProjectsDirName, StringComparison.Ordinal) && segs.Length >= 2)
        {
            // Project doc ids are <project>/<relative-doc-path> (no .md).
            var tail = string.Join('/', segs.Skip(1));
            if (tail.EndsWith(".md", StringComparison.OrdinalIgnoreCase)) tail = tail[..^3];
            return ("projects", tail);
        }
        return null;
    }
}
