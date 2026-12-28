// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Collections;
using static XenoAtom.Drawing.MessageResources;

namespace XenoAtom.Drawing;

internal enum GlyphOp : byte
{
    End, Transform, PopTransform, Path, Rect, PopClip, Group, PopGroup, Solid, Linear, Radial, Sweep, Bitmap,
}

public sealed partial class PictureWriter
{
    private sealed class GlyphWriter(PictureWriter owner) : IGlyphPainter
    {
        private MessageWriter Out => owner._out;

        private void Begin(GlyphOp op)
        {
            owner.Charge(768);
            Out.Byte((byte)op);
        }

        public void PushTransform(in Matrix3x2F64 transform)
        {
            Begin(GlyphOp.Transform);
            Out.Transform(transform);
        }

        public void PopTransform() => Begin(GlyphOp.PopTransform);

        public void PushClip(GeometryPath outline)
        {
            Begin(GlyphOp.Path);
            // A glyph can add a clip long after its source was sent. Number these paths within the source.
            var sent = owner.Current.Value as SentGlyphs ?? throw new InvalidOperationException("Missing glyph table.");
            var clips = sent.Clips ??= new();
            if (clips.TryGetValue(outline, out var clip))
            {
                Out.Int(clip.Index);
                return;
            }
            Out.Int(sent.ClipCount);
            clips.Add(outline, new(sent.ClipCount++));
            owner.WritePath(outline);
        }

        public void PushClip(RectF64 rect)
        {
            Begin(GlyphOp.Rect);
            Out.Rect(rect);
        }

        public void PopClip() => Begin(GlyphOp.PopClip);

        public void PushGroup() => Begin(GlyphOp.Group);

        public void PopGroup(BlendMode mode)
        {
            Begin(GlyphOp.PopGroup);
            Out.Byte((uint)mode <= (uint)BlendMode.Luminosity ? (byte)mode : (byte)BlendMode.SourceOver);
        }

        public void Fill(GlyphColor color)
        {
            Begin(GlyphOp.Solid);
            WriteColor(color);
        }

        private void WriteColor(GlyphColor color)
        {
            Out.Flag(color.IsTextColor);
            if (color.IsTextColor)
            {
                Out.Float(color.Alpha);
            }
            else
            {
                Out.Color(color.Resolve(default));
            }
        }

        private void WriteStops(in GlyphColorLine colors)
        {
            Out.Byte((uint)colors.Spread <= (uint)GradientSpread.Reflect ? (byte)colors.Spread : (byte)GradientSpread.Pad);
            Out.Int(colors.Stops.Length);
            owner.Charge(48L * colors.Stops.Length);
            foreach (var stop in colors.Stops)
            {
                Out.Number(stop.Offset);
                WriteColor(stop.Color);
            }
        }

        public void FillLinear(PointF64 start, PointF64 end, in GlyphColorLine colors)
        {
            Begin(GlyphOp.Linear);
            Out.Point(start);
            Out.Point(end);
            WriteStops(colors);
        }

        public void FillRadial(PointF64 startCenter, double startRadius, PointF64 endCenter, double endRadius, in GlyphColorLine colors)
        {
            Begin(GlyphOp.Radial);
            Out.Point(startCenter);
            Out.Point(endCenter);
            Out.Number(startRadius);
            Out.Number(endRadius);
            WriteStops(colors);
        }

        public void FillSweep(PointF64 center, double startAngle, double endAngle, in GlyphColorLine colors)
        {
            Begin(GlyphOp.Sweep);
            Out.Point(center);
            Out.Number(startAngle);
            Out.Number(endAngle);
            WriteStops(colors);
        }

        public void DrawBitmap(in GlyphBitmap bitmap)
        {
            Begin(GlyphOp.Bitmap);
            Out.Rect(bitmap.Bounds);
            Out.Byte((byte)bitmap.Format);
            if (bitmap.Format != GlyphBitmapFormat.File)
            {
                Out.Size(bitmap.Size);
            }
            Out.Int(bitmap.Data.Length);
            owner.Charge(bitmap.Data.Length);
            Out.Bytes(bitmap.Data);
        }
    }
}

internal sealed class GlyphCommand(GlyphOp op)
{
    internal Matrix3x2F64 Transform;
    internal GeometryPath? Path;
    internal RectF64 Bounds;
    internal BlendMode Mode;
    internal GlyphColor Color;
    internal PointF64 First;
    internal PointF64 Second;
    internal double Start;
    internal double End;
    internal GradientSpread Spread;
    internal GlyphColorStop[] Stops = [];
    internal Size32 Size;
    internal byte[] Data = [];

    internal void Draw(IGlyphPainter painter)
    {
        switch (op)
        {
            case GlyphOp.Transform:
                painter.PushTransform(Transform);
                break;
            case GlyphOp.PopTransform:
                painter.PopTransform();
                break;
            case GlyphOp.Path when Path is { } path:
                painter.PushClip(path);
                break;
            case GlyphOp.Rect:
                painter.PushClip(Bounds);
                break;
            case GlyphOp.PopClip:
                painter.PopClip();
                break;
            case GlyphOp.Group:
                painter.PushGroup();
                break;
            case GlyphOp.PopGroup:
                painter.PopGroup(Mode);
                break;
            case GlyphOp.Solid:
                painter.Fill(Color);
                break;
            case GlyphOp.Linear:
                painter.FillLinear(First, Second, new GlyphColorLine(Stops, Spread));
                break;
            case GlyphOp.Radial:
                painter.FillRadial(First, Start, Second, End, new GlyphColorLine(Stops, Spread));
                break;
            case GlyphOp.Sweep:
                painter.FillSweep(First, Start, End, new GlyphColorLine(Stops, Spread));
                break;
            case GlyphOp.Bitmap:
                painter.DrawBitmap(Size == default ? GlyphBitmap.FromFile(Data, Bounds) : GlyphBitmap.FromBgra8PremultipliedEncoded(Data, Size, Bounds));
                break;
        }
    }
}

public sealed partial class PictureLoader
{
    private static GlyphColor ReadGlyphColor(ref MessageReader input)
        => input.Flag() ? GlyphColor.FromText(input.Float()) : new GlyphColor(input.Color());

    private GlyphCommand[]? ReadPainting(ref MessageReader input, LoadedGlyphSource source)
    {
        var commands = new UnsafeList<GlyphCommand>();
        var ends = new UnsafeList<GlyphOp>();
        while (true)
        {
            var op = (GlyphOp)input.Tag((int)GlyphOp.Bitmap);
            if (op == GlyphOp.End)
            {
                Require(ends.Count == 0);
                return input.Flag() ? commands.AsSpan().ToArray() : null;
            }
            Charge(768);
            var command = new GlyphCommand(op);
            commands.Add(command);
            switch (op)
            {
                case GlyphOp.Transform:
                    command.Transform = input.Transform();
                    ends.Add(GlyphOp.PopTransform);
                    break;
                case GlyphOp.Path:
                    var index = input.Int();
                    Require((uint)index <= (uint)source.Clips.Count);
                    if (index == source.Clips.Count)
                    {
                        source.Clips.Add(ReadPath(ref input));
                    }
                    command.Path = source.Clips[index];
                    ends.Add(GlyphOp.PopClip);
                    break;
                case GlyphOp.Rect:
                    command.Bounds = input.Rect();
                    ends.Add(GlyphOp.PopClip);
                    break;
                case GlyphOp.Group:
                    ends.Add(GlyphOp.PopGroup);
                    break;
                case GlyphOp.PopGroup or GlyphOp.PopTransform or GlyphOp.PopClip:
                    Require(ends.Count > 0 && ends.Pop() == op);
                    if (op == GlyphOp.PopGroup)
                    {
                        command.Mode = (BlendMode)input.Tag((int)BlendMode.Luminosity);
                    }
                    break;
                case GlyphOp.Solid:
                    command.Color = ReadGlyphColor(ref input);
                    break;
                case GlyphOp.Linear or GlyphOp.Radial or GlyphOp.Sweep:
                    command.First = input.Point();
                    if (op != GlyphOp.Sweep)
                    {
                        command.Second = input.Point();
                    }
                    if (op != GlyphOp.Linear)
                    {
                        command.Start = input.Number();
                        command.End = input.Number();
                    }
                    command.Spread = (GradientSpread)input.Tag((int)GradientSpread.Reflect);
                    var count = input.Count(13);
                    Charge(48L * count);
                    command.Stops = new GlyphColorStop[count];
                    for (var i = 0; i < count; i++)
                    {
                        command.Stops[i] = new(input.Number(), ReadGlyphColor(ref input));
                    }
                    break;
                case GlyphOp.Bitmap:
                    command.Bounds = input.Rect();
                    var format = (GlyphBitmapFormat)input.Tag((int)GlyphBitmapFormat.Bgra8PremultipliedEncoded);
                    if (format != GlyphBitmapFormat.File)
                    {
                        command.Size = input.Dimensions();
                    }
                    var data = input.Take(input.Int());
                    Require(format == GlyphBitmapFormat.File || (long)command.Size.Width * command.Size.Height * 4 == data.Length);
                    Charge(data.Length);
                    // The renderer applies its glyph decoder limits to files, just as for a local source.
                    command.Data = data.ToArray();
                    break;
            }
        }
    }
}
