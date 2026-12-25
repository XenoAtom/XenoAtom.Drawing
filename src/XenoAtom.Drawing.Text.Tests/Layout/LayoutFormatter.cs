using System.Globalization;
using System.Text;
using XenoAtom.Drawing.Text.Layout;

namespace XenoAtom.Drawing.Text.Tests.Layout;

/// <summary>Writes a layout as text that a person can read and a test can compare.</summary>
internal static class LayoutFormatter
{
    public static string Format(TextLayout layout)
    {
        var result = new StringBuilder();
        Append($"size {layout.Width:0.##} x {layout.Height:0.##}{(layout.IsTruncated ? ", truncated" : "")}\n");
        foreach (var line in layout.Lines)
        {
            Append($"line {line.Range.Start}..{line.Range.End}, content to {line.ContentEnd}: x {line.Left:0.##}, y {line.Top:0.##}, ");
            Append($"width {line.Width:0.##}, height {line.Height:0.##}, baseline {line.Baseline:0.##}");
            result.Append(line.IsRightToLeft ? ", from right to left" : "").Append(line.HasEllipsis ? ", ellipsis" : "").Append('\n');
            foreach (var run in layout.RunArray.AsSpan(line.FirstRun, line.RunCount))
            {
                var text = run.IsAdded ? "added" : $"\"{Escape(layout.Text[run.Start..run.End])}\"";
                Append($"  {(run.IsRightToLeft ? '<' : '>')} {text} x {run.X:0.##}, width {run.Width:0.##}");
                if (run.Kind != TextItemKind.Text)
                {
                    result.Append(", ").Append(run.Kind);
                }
                else if (run.GlyphCount > 0)
                {
                    Append($", {run.Font!.Face.FamilyName} {run.Font.Size:0.##}:");
                    for (var i = run.GlyphStart; i < run.GlyphStart + run.GlyphCount; i++)
                    {
                        Append($" {layout.GlyphIdArray[i]}@{layout.GlyphPlaceArray[i].X:0.##}");
                        if (Math.Abs(layout.GlyphPlaceArray[i].Y) >= 0.005)
                        {
                            Append($",{layout.GlyphPlaceArray[i].Y:0.##}");
                        }
                    }
                }
                result.Append('\n');
            }
        }
        foreach (var box in layout.Boxes)
        {
            Append($"box {box.Index}: {FormatBounds(box.Bounds)}\n");
        }
        foreach (var decoration in layout.Decorations)
        {
            Append($"decoration: {FormatBounds(decoration.Bounds)}\n");
        }
        return result.ToString();

        void Append(FormattableString text) => result.Append(FormattableString.Invariant(text));
    }

    public static string Escape(string text)
    {
        var result = new StringBuilder();
        foreach (var unit in text)
        {
            result.Append(unit is >= ' ' and < '\u007F' ? unit.ToString() : string.Create(CultureInfo.InvariantCulture, $"\\u{(int)unit:X4}"));
        }
        return result.ToString();
    }

    private static string FormatBounds(RectF64 bounds) =>
        FormattableString.Invariant($"x {bounds.Left:0.##}, y {bounds.Top:0.##}, width {bounds.Width:0.##}, height {bounds.Height:0.##}");
}
