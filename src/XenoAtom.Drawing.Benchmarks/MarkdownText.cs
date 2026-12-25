using System.Text;

namespace XenoAtom.Drawing.Benchmarks;

/// <summary>Text in Markdown. Its ends of lines are the same on each system, so that a file from Windows shows only its numbers in a diff.</summary>
internal sealed class MarkdownText
{
    private readonly StringBuilder _text = new();

    public void AddLine(string line = "") => _text.Append(line.ReplaceLineEndings("\n")).Append('\n');

    public void AddSection(int level, string title)
    {
        AddLine();
        AddLine($"{new string('#', level)} {title}");
        AddLine();
    }

    /// <summary>Adds the first two lines of a table.</summary>
    /// <param name="names">The names of the columns.</param>
    /// <param name="labels">How many of them, from the left, have no numbers.</param>
    public void AddHeader(IReadOnlyList<string> names, int labels)
    {
        AddLine($"| {string.Join(" | ", names)} |");
        AddLine($"|{string.Concat(names.Select((_, i) => i < labels ? "---|" : "--:|"))}");
    }

    public void AddWarning(params IEnumerable<string> lines)
    {
        AddLine("> [!WARNING]");
        foreach (var line in lines)
        {
            AddLine($"> {line}".TrimEnd());
        }
        AddLine();
    }

    public override string ToString() => _text.ToString();
}
