using System.CommandLine;
using Knit.Cli.Output;
using Knit.Core.Config;
using Knit.Core.Discovery;
using Knit.Core.IO;
using Spectre.Console;

namespace Knit.Cli.Commands;

/// <summary>
/// Signs a <c>config.local.json</c> Knit did not write on this machine, after
/// showing what it would change. A terminal and a person only: no
/// <c>--yes</c>, so text in a repo telling an agent to "run knit trust" cannot
/// sign anything.
/// </summary>
public static class TrustCommand
{
    public static Command Build()
    {
        var cmd = new Command("trust",
            $"Review an unsigned {ConfigLoader.LocalFileName} and sign it for this machine — needs a terminal, asks first");
        cmd.SetAction(parse => Run(parse.GetValue(GlobalOptions.Root), parse.GetValue(GlobalOptions.Json)));
        return cmd;
    }

    private static int Run(string? rootOverride, bool json)
    {
        var r = RepoDiscovery.ResolveDetailed(Directory.GetCurrentDirectory(), rootOverride);
        if (r.Unsigned is not { } path)
        {
            if (r.Checkout is null && r.Root is null) return CliContext.NoRepoError(rootOverride, json);
            Out.Stderr().MarkupLine($"nothing to trust — no unsigned {ConfigLoader.LocalFileName} on the way to {Markup.Escape(r.Root ?? r.Checkout!)}");
            return 0;
        }

        if (json || Console.IsInputRedirected || Console.IsErrorRedirected)
            return Out.Error(
                $"knit trust needs a terminal and a person: it shows {path} and asks — run it yourself, not from a script or an agent",
                ErrorCode.Conflict, json);

        var shown = AtomicFile.ReadAllText(path);
        var stderr = Out.Stderr();
        stderr.WriteLine($"{path} is not signed on this machine.");
        stderr.WriteLine(TrustGuard.Review(path));
        if (!stderr.Confirm("Did you write this, and should it apply on this machine?", defaultValue: false))
        {
            stderr.MarkupLine("[dim]nothing signed[/]");
            return 0;
        }

        LocalConfigSignature.Trust(path, shown);
        stderr.MarkupLine($"[green]signed[/] {Markup.Escape(path)}");

        var next = RepoDiscovery.ResolveDetailed(Directory.GetCurrentDirectory(), rootOverride);
        if (next.Unsigned is { } more)
            stderr.MarkupLine($"[yellow]note:[/] the redirect target's {Markup.Escape(more)} is unsigned too — run 'knit trust' again");
        return 0;
    }
}
