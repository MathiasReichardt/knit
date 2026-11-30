using System.CommandLine;
using Knit.Cli.Commands;
using Knit.Cli.Output;
using Knit.Core.Config;
using Knit.Core.Discovery;

namespace Knit.Cli;

/// <summary>
/// A <c>config.local.json</c> this machine did not sign refuses every command
/// but <c>trust</c> and the ones that read no repo. Runs before the other
/// guards: they resolve the root, and resolving an unsigned redirect would
/// already open the path it names.
/// </summary>
public static class TrustGuard
{
    private static readonly HashSet<string> Exempt = ["trust", "version", "licenses"];

    public static int? Check(ParseResult parse, string[] args)
    {
        if (parse.Errors.Count > 0) return null;
        if (args.Contains("--help") || args.Contains("-h")) return null;
        if (parse.CommandResult.Command is RootCommand) return null;
        if (Exempt.Contains(parse.CommandResult.Command.Name)) return null;

        var r = RepoDiscovery.ResolveDetailed(Directory.GetCurrentDirectory(), parse.GetValue(GlobalOptions.Root));
        return r.Unsigned is { } path
            ? Out.Error(Refusal(path), ErrorCode.Conflict, parse.GetValue(GlobalOptions.Json))
            : null;
    }

    internal static string Refusal(string path) =>
        $"{path} is not signed on this machine — it came with the repo, a download or a copy, or was edited " +
        $"by hand, so knit applies none of it and runs no command until that is settled.\n{Review(path)}\n" +
        "Came with the repo or a download: delete the file. Wrote it yourself: review it and run 'knit trust' on a terminal.";

    /// <summary>What the file would change, key by key — shared with <c>knit trust</c>, which asks on it.</summary>
    internal static string Review(string path)
    {
        var lines = ConfigLoader.ReadFile(path).Node is { } node ? LocalConfigSignature.Describe(node) : [];
        return lines.Count == 0
            ? "It sets nothing."
            : "It would set:\n  " + string.Join("\n  ", lines) + "\n" +
              "A network path makes Windows sign in to that host as you; a mount outside the repo lets 'knit web' serve its files.";
    }
}
