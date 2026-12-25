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
    public UnsafeList<InlineBox> Boxes = new();

    /// <summary>What a layout needs to know about a box.</summary>
    /// <param name="Index">The place in the text.</param>
    /// <param name="Size">The size.</param>
    /// <param name="Baseline">The distance from the top of the box down to the baseline of the line.</param>
    public readonly record struct InlineBox(int Index, SizeF64 Size, double Baseline);

    public void Clear()
    {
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
                last.Style = new ResolvedStyle(style); // Nothing has the last one.
                return;
            }
        }
        Styles.Add((start, new ResolvedStyle(style)));
    }
}
