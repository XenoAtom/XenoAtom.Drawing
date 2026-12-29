// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Collections;

namespace XenoAtom.Drawing.Text.Layout;

/// <summary>The text of a layout with its styles and its boxes.</summary>
internal sealed class TextContent
{
    /// <summary>The character that stands for a box in the text.</summary>
    public const char BoxCharacter = '\uFFFC';

    public UnsafeList<char> Text = new();

    /// <summary>Where each style starts. The first one starts at 0.</summary>
    public UnsafeList<(int Start, ResolvedStyle Style)> Styles = new();

    /// <summary>The boxes, in the order of the text.</summary>
    public UnsafeList<Box> Boxes = new();

    /// <summary>How many styles are kept for the next text.</summary>
    private const int MaximumSpareStyles = 1024;

    // The styles of earlier texts. Each one is only used once in a text, because the composer takes parts with the same object for one part.
    private UnsafeList<ResolvedStyle> _spareStyles = new();

    /// <summary>What a layout needs to know about a box.</summary>
    /// <param name="Index">The place in the text.</param>
    /// <param name="Size">The size.</param>
    /// <param name="Baseline">The distance from the top of the box down to the baseline of the line.</param>
    public readonly record struct Box(int Index, SizeF64 Size, double Baseline);

    public void Clear()
    {
        if (_spareStyles.Count + Styles.Count > MaximumSpareStyles)
        {
            _spareStyles.Clear(); // Those of the last text are more likely to come again.
        }
        foreach (ref readonly var style in Styles.AsSpan()[..Math.Min(Styles.Count, MaximumSpareStyles)])
        {
            _spareStyles.Add(style.Style);
        }
        Text.Clear();
        Styles.Clear();
        Boxes.Clear();
    }

    /// <summary>Gives back the buffers of a long text.</summary>
    public void Trim()
    {
        Text = new();
        Styles = new();
        Boxes = new();
        _spareStyles = new();
    }

    public void AddText(ReadOnlySpan<char> text)
    {
        var start = Text.Count;
        var count = checked(start + text.Length);
        Text.UnsafeSetCount(capacity: count <= Text.Capacity ? Text.Capacity : (int)Math.Max(count, Math.Min(2L * Text.Capacity, Array.MaxLength)), count: count);
        text.CopyTo(Text.AsSpan()[start..]);
    }

    public void SetStyle(TextStyle style)
    {
        var start = Text.Count;
        if (Styles.Count > 0)
        {
            ref var last = ref Styles[Styles.Count - 1];
            if (ReferenceEquals(last.Style.Style, style) || last.Style.Style.Equals(style))
            {
                return;
            }
            if (last.Start == start)
            {
                last.Style = Resolve(style); // Nothing has the last one.
                return;
            }
        }
        Styles.Add((start, Resolve(style)));
    }

    private ResolvedStyle Resolve(TextStyle style)
    {
        var spares = _spareStyles.AsSpan();
        for (var i = 0; i < spares.Length; i++)
        {
            if (ReferenceEquals(spares[i].Style, style))
            {
                var found = spares[i];
                spares[i] = spares[^1];
                _spareStyles.RemoveAt(spares.Length - 1);
                return found;
            }
        }
        return new ResolvedStyle(style);
    }
}
