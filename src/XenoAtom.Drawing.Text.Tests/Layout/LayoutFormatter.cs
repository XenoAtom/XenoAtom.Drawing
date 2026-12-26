using System.Globalization;
using System.Text;

namespace XenoAtom.Drawing.Text.Tests.Layout;

/// <summary>Writes a layout as text that a person can read and a test can compare. The places of glyphs count from the left side of their run.</summary>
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
                var text = run.IsAdded ? "added" : $"\"{Escape(layout.Text[run.Range.Start..run.Range.End])}\"";
                Append($"  {(run.IsRightToLeft ? '<' : '>')} {text} x {run.Left:0.##}, width {run.Width:0.##}");
                if (run.Glyphs is { } glyphs)
                {
                    Append($", {run.Font.Face.FamilyName} {glyphs.Size:0.##}:");
                    for (var i = 0; i < glyphs.Count; i++)
                    {
                        var place = glyphs.Positions[i] - new PointF64(run.Left, line.Baseline);
                        Append($" {glyphs.Glyphs[i]}@{place.Width:0.##}");
                        if (Math.Abs(place.Height) >= 0.005)
                        {
                            Append($",{place.Height:0.##}");
                        }
                    }
                }
                result.Append('\n');
            }
        }
        foreach (var box in layout.InlineBoxes)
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
