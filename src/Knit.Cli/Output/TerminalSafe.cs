using System.Text;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace Knit.Cli.Output;

/// <summary>
/// Shows control characters in repo text (titles, bodies, comments) instead of
/// sending them to the terminal: a raw ESC there writes the clipboard (OSC 52),
/// fakes a link (OSC 8) or hides text. Runs on every console knit creates, so
/// no call site has to remember it; Spectre's own styling is added after it.
/// </summary>
internal sealed class TerminalSafe : IRenderHook
{
    public static readonly TerminalSafe Hook = new();

    public IEnumerable<IRenderable> Process(RenderOptions options, IEnumerable<IRenderable> renderables) =>
        renderables.Select(r => (IRenderable)new Cleaned(r));

    public static string Clean(string text)
    {
        if (!text.Any(IsUnsafe)) return text;
        var sb = new StringBuilder(text.Length + 8);
        foreach (var c in text)
        {
            if (!IsUnsafe(c)) sb.Append(c);
            else if (c == '\r') { }
            else if (c < 0x20) sb.Append('^').Append((char)(c + 0x40));
            else if (c == 0x7F) sb.Append("^?");
            else sb.Append('�');
        }
        return sb.ToString();
    }

    // C0 (bar \n and \t), DEL and C1. A lone \r would let a title overwrite its own line.
    private static bool IsUnsafe(char c) =>
        (c < 0x20 && c is not '\n' and not '\t') || c is >= '\x7F' and <= '\x9F';

    private sealed class Cleaned(IRenderable inner) : IRenderable
    {
        public Measurement Measure(RenderOptions options, int maxWidth) => inner.Measure(options, maxWidth);

        public IEnumerable<Segment> Render(RenderOptions options, int maxWidth) =>
            inner.Render(options, maxWidth).Select(s => s.IsControlCode || s.IsLineBreak ? s : CleanSegment(s));

        private static Segment CleanSegment(Segment s)
        {
            var text = Clean(s.Text);
            return ReferenceEquals(text, s.Text) ? s : new Segment(text, s.Style);
        }
    }
}
