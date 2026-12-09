using System.Text;
using Knit.Core.Domain;
using Knit.Core.IO;
using Knit.Data;

namespace Knit.Core.Tests;

/// <summary>A rewrite keeps the file's CRLF line ends and BOM: a CRLF repo without autocrlf would see every line change.</summary>
public class LineEndingTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "knit-eol-" + Guid.NewGuid().ToString("N"));

    public LineEndingTests() => Directory.CreateDirectory(Path.Combine(_root, ".knit", "items"));

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private static readonly byte[] Bom = Encoding.UTF8.Preamble.ToArray();

    private static void AssertCrlf(byte[] bytes)
    {
        var text = Encoding.UTF8.GetString(bytes);
        Assert.Contains("\r\n", text);
        Assert.DoesNotContain("\n", text.Replace("\r\n", ""));
    }

    [Fact]
    public void An_item_rewrite_keeps_crlf_and_the_bom_and_a_second_write_from_the_same_store_is_not_a_conflict()
    {
        var file = new ItemStore(_root).Write(new Item { Id = "abcd1234", Title = "Seed", Type = ItemType.Task, State = ItemState.Todo, Body = "One.\nTwo.\n" });
        File.WriteAllBytes(file, [.. Bom, .. Encoding.UTF8.GetBytes(File.ReadAllText(file).Replace("\n", "\r\n"))]);

        var store = new ItemStore(_root);
        store.Write(store.Read("abcd1234")! with { Title = "Renamed" });
        store.Write(store.Read("abcd1234")! with { State = ItemState.Done });

        var bytes = File.ReadAllBytes(file);
        Assert.True(bytes.AsSpan().StartsWith(Bom));
        AssertCrlf(bytes[Bom.Length..]);
        Assert.Equal(ItemState.Done, new ItemStore(_root).Read("abcd1234")!.State);
    }

    [Fact]
    public void A_text_rewrite_keeps_crlf_and_normalises_mixed_content_to_it()
    {
        var file = Path.Combine(_root, "doc.md");
        File.WriteAllText(file, "# Doc\r\n\r\nold\r\n");

        AtomicFile.WriteAllText(file, "# Doc\n\nnew\r\nline\n");

        Assert.Equal("# Doc\r\n\r\nnew\r\nline\r\n", File.ReadAllText(file));
    }

    [Fact]
    public void An_lf_file_and_a_new_file_get_lf()
    {
        var lf = Path.Combine(_root, "lf.md");
        File.WriteAllText(lf, "a\nb\n");
        AtomicFile.WriteAllText(lf, "a\r\nc\n");
        AtomicFile.WriteAllText(Path.Combine(_root, "new.md"), "x\r\ny\n");

        Assert.Equal("a\nc\n", File.ReadAllText(lf));
        Assert.Equal("x\ny\n", File.ReadAllText(Path.Combine(_root, "new.md")));
    }
}
