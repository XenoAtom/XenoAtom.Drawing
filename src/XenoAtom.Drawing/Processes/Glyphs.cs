// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using XenoAtom.Collections;
using static XenoAtom.Drawing.MessageResources;

namespace XenoAtom.Drawing;

public sealed partial class PictureWriter
{
    private sealed class SentGlyphs
    {
        internal UnsafeDictionary<uint, byte> Numbers = new();

        internal ConditionalWeakTable<GeometryPath, ClipIndex>? Clips;
        internal int ClipCount;
    }

    private sealed record ClipIndex(int Index);

    private readonly PathBuilder _outline = new();

    private GlyphWriter? _painter;

    private void WriteSource(GlyphSource source)
    {
        _out.Number(source.XHeightEm);
        _out.Number(source.CapHeightEm);
        Current.Value = new SentGlyphs();
    }

    private void WriteText(string text)
    {
        Charge(2L * text.Length);
        _out.Int(text.Length);
        _out.Bytes(MemoryMarshal.AsBytes(text.AsSpan()));
    }

    private void WriteRun(GlyphRun run)
    {
        Ref(run.Source);
        Ref(run.Text);
        if (_discover)
        {
            return;
        }
        _out.Number(run.Size);
        _out.Flag(run.IsVertical);
        _out.Flag(!run.Rotations.IsEmpty);
        _out.Int(run.Count);
        Charge(96L * run.Count);

        var parent = Current;
        var source = Known(run.Source) ?? throw new InvalidOperationException("Missing glyph source.");
        var sent = source.Value as SentGlyphs ?? throw new InvalidOperationException("Missing glyph table.");
        for (var i = 0; i < run.Count; i++)
        {
            var glyph = run.Glyphs[i];
            _out.UInt(glyph);
            _out.Point(run.Positions[i]);
            if (!run.Rotations.IsEmpty)
            {
                _out.Number(run.Rotations[i].Cos);
                _out.Number(run.Rotations[i].Sin);
            }
            if (run.Text is not null)
            {
                _out.Int(run.Clusters[i].Start);
                _out.Int(run.Clusters[i].End);
            }
            if (sent.Numbers.TryAdd(glyph, 0))
            {
                // Both sides encounter each number in the same order. Only its first use carries the glyph.
                _current = source;
                WriteGlyph(run.Source, glyph);
                _current = parent;
            }
        }
    }

    private void WriteGlyph(GlyphSource source, uint number)
    {
        Charge(1024);
        var kind = source.GetKind(number);
        _out.Byte((uint)kind <= (uint)GlyphKind.Painting ? (byte)kind : (byte)GlyphKind.Outline);
        _out.Rect(source.GetBounds(number));
        var outline = source.TryGetOutline(number, _outline.Clear());
        _out.Flag(outline);
        if (outline)
        {
            WritePath(_outline.Build());
        }
        if (kind == GlyphKind.Painting)
        {
            var painted = source.TryPaint(number, _painter ??= new GlyphWriter(this));
            _out.Byte((byte)GlyphOp.End);
            _out.Flag(painted);
        }
    }
}

public sealed partial class PictureLoader
{
    // Recording a run immediately asks for glyph bounds. Undo additions if a later record fails.
    private UnsafeList<(LoadedGlyphSource Source, uint Number)> _addedGlyphs = new();

    private static LoadedGlyphSource ReadSource(ref MessageReader input) => new(input.Number(), input.Number());

    private string ReadText(ref MessageReader input)
    {
        var count = input.Count(2);
        Charge(2L * count);
        return new string(MemoryMarshal.Cast<byte, char>(input.Take(2 * count)));
    }

    private GlyphRun ReadRun(ref MessageReader input)
    {
        var font = Reference(input.UInt());
        Require(font.Value is LoadedGlyphSource);
        var source = (LoadedGlyphSource)font.Value;
        var text = Optional<string>(ref input);
        var size = input.Number();
        Require(size >= 0 && double.IsFinite(size));
        var vertical = input.Flag();
        var turned = input.Flag();
        var count = input.Count(20 + (turned ? 16 : 0) + (text is null ? 0 : 8));
        Charge(96L * count);
        var glyphs = new uint[count];
        var positions = new PointF64[count];
        GlyphRotation[] rotations = turned ? new GlyphRotation[count] : [];
        TextRange[] clusters = text is not null ? new TextRange[count] : [];
        var parent = Current;
        for (var i = 0; i < count; i++)
        {
            var number = input.UInt();
            glyphs[i] = number;
            positions[i] = input.Point();
            if (turned)
            {
                var direction = new SizeF64(input.Number(), input.Number());
                var rotation = GlyphRotation.FromDirection(direction);
                Require(rotation.Cos.Equals(direction.Width) && rotation.Sin.Equals(direction.Height));
                rotations[i] = rotation;
            }
            if (text is not null)
            {
                var start = input.Int();
                var end = input.Int();
                Require(start >= 0 && start <= end && end <= text.Length);
                clusters[i] = new(start, end);
            }
            if (!source.Has(number))
            {
                _current = font;
                Charge(1024);
                var kind = (GlyphKind)input.Tag((int)GlyphKind.Painting);
                var bounds = input.Rect();
                var path = input.Flag() ? ReadPath(ref input) : null;
                var painting = kind == GlyphKind.Painting ? ReadPainting(ref input, source) : null;
                source.Add(number, new(kind, bounds, path, painting));
                _addedGlyphs.Add((source, number));
                _current = parent;
            }
        }
        return text is null
            ? new GlyphRun(source, size, glyphs, positions, rotations) { IsVertical = vertical }
            : new GlyphRun(source, size, glyphs, positions, rotations, text, clusters) { IsVertical = vertical };
    }
}

// Appending shapes for a later frame must not race a thread reading an earlier run.
internal sealed class LoadedGlyphSource(double xHeight, double capHeight) : GlyphSource
{
    internal UnsafeList<GeometryPath> Clips = new();

    internal sealed record Glyph(GlyphKind Kind, RectF64 Bounds, GeometryPath? Outline, GlyphCommand[]? Painting);

    private readonly Lock _lock = new();

    private UnsafeDictionary<uint, Glyph> _glyphs = new();

    public override double XHeightEm => xHeight;

    public override double CapHeightEm => capHeight;

    internal bool Has(uint number) => Find(number) is not null;

    internal void Add(uint number, Glyph glyph)
    {
        lock (_lock)
        {
            _glyphs.Add(number, glyph);
        }
    }

    internal void Remove(uint number)
    {
        lock (_lock)
        {
            _glyphs.Remove(number);
        }
    }

    private Glyph? Find(uint number)
    {
        lock (_lock)
        {
            return _glyphs.TryGetValue(number, out var glyph) ? glyph : null;
        }
    }

    public override GlyphKind GetKind(uint glyph) => Find(glyph)?.Kind ?? GlyphKind.Empty;

    public override RectF64 GetBounds(uint glyph) => Find(glyph)?.Bounds ?? default;

    public override bool TryGetOutline(uint glyph, PathBuilder builder)
    {
        if (Find(glyph)?.Outline is not { } path)
        {
            return false;
        }
        builder.AddPath(path);
        return true;
    }

    public override bool TryPaint(uint glyph, IGlyphPainter painter)
    {
        if (Find(glyph)?.Painting is not { } commands)
        {
            return false;
        }
        foreach (var command in commands)
        {
            command.Draw(painter);
        }
        return true;
    }
}
