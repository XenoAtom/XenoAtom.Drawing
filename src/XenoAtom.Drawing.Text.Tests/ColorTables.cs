using System.Buffers.Binary;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Text.Tests;

/// <summary>Writes the tables <c>COLR</c> and <c>CPAL</c> of color fonts.</summary>
internal static class ColorTables
{
    /// <summary>Creates a table <c>CPAL</c>.</summary>
    /// <param name="palettes">The colors of each palette. All have the same number of them.</param>
    public static byte[] CreatePalettes(params ReadOnlySpan<ColorRgba8[]> palettes)
    {
        var count = palettes[0].Length;
        var writer = new Writer();
        writer.Write16(0); // Version
        writer.Write16(count);
        writer.Write16(palettes.Length);
        writer.Write16(count * palettes.Length);
        writer.Write32(12 + 2 * palettes.Length); // The offset of the colors
        WriteColors(writer, palettes);
        return writer.ToArray();
    }

    /// <summary>Creates version 1 of a table <c>CPAL</c>, which says for which background a palette is.</summary>
    /// <param name="flags">For each palette, 1 for a light background, 2 for a dark one, 3 for both.</param>
    /// <param name="names">For each palette, the number of its name in the table <c>name</c>.</param>
    /// <param name="palettes">The colors of each palette. All have the same number of them.</param>
    public static byte[] CreatePalettes(int[] flags, int[] names, params ReadOnlySpan<ColorRgba8[]> palettes)
    {
        var count = palettes[0].Length;
        var end = 12 + 2 * palettes.Length + 12 + 4 * count * palettes.Length;
        var writer = new Writer();
        writer.Write16(1); // Version
        writer.Write16(count);
        writer.Write16(palettes.Length);
        writer.Write16(count * palettes.Length);
        writer.Write32(end - 4 * count * palettes.Length); // The offset of the colors
        for (var i = 0; i < palettes.Length; i++)
        {
            writer.Write16(i * count);
        }
        writer.Write32(end); // The offset of the flags
        writer.Write32(end + 4 * flags.Length); // The offset of the names
        writer.Write32(0); // The colors have no names.
        WriteColors(writer, palettes, withStarts: false);
        foreach (var flag in flags)
        {
            writer.Write32(flag);
        }
        foreach (var name in names)
        {
            writer.Write16(name);
        }
        return writer.ToArray();
    }

    private static void WriteColors(Writer writer, ReadOnlySpan<ColorRgba8[]> palettes, bool withStarts = true)
    {
        for (var i = 0; withStarts && i < palettes.Length; i++)
        {
            writer.Write16(i * palettes[i].Length);
        }
        foreach (var palette in palettes)
        {
            foreach (var color in palette)
            {
                writer.Write([color.B, color.G, color.R, color.A]);
            }
        }
    }

    /// <summary>Creates a table <c>sbix</c>: bitmaps as fonts of Apple have them.</summary>
    /// <param name="glyphCount">The number of glyphs of the font.</param>
    /// <param name="glyph">The glyph that has a bitmap.</param>
    /// <param name="bitmaps">For each size its pixels per em, the place of the lower left corner in pixels, and the file.</param>
    public static byte[] CreateBitmaps(int glyphCount, int glyph, params ReadOnlySpan<(int PixelsPerEm, int X, int Y, byte[] File)> bitmaps)
    {
        var writer = new Writer();
        writer.Write16(1); // Version
        writer.Write16(1); // Flags
        writer.Write32(bitmaps.Length);
        writer.Write(new byte[4 * bitmaps.Length]);
        for (var i = 0; i < bitmaps.Length; i++)
        {
            var (pixelsPerEm, x, y, file) = bitmaps[i];
            writer.Patch32(8 + 4 * i, writer.Length);
            writer.Write16(pixelsPerEm);
            writer.Write16(72); // Pixels per inch
            var start = 4 + 4 * (glyphCount + 1);
            for (var j = 0; j <= glyphCount; j++)
            {
                writer.Write32(j <= glyph ? start : start + 8 + file.Length);
            }
            writer.Write16(x);
            writer.Write16(y);
            writer.Write("png "u8);
            writer.Write(file);
        }
        return writer.ToArray();
    }

    /// <summary>Creates version 0 of a table <c>COLR</c>: glyphs that are layers with one color each.</summary>
    /// <param name="glyph">The glyph that has the layers.</param>
    /// <param name="layers">The glyph and the color of each layer, from the lowest one.</param>
    public static byte[] CreateLayers(int glyph, params ReadOnlySpan<(int Glyph, int Color)> layers)
    {
        var writer = new Writer();
        writer.Write16(0); // Version
        writer.Write16(1); // The number of glyphs
        writer.Write32(14); // The offset of the glyphs
        writer.Write32(20); // The offset of the layers
        writer.Write16(layers.Length);
        writer.Write16(glyph);
        writer.Write16(0); // Its first layer
        writer.Write16(layers.Length);
        foreach (var layer in layers)
        {
            writer.Write16(layer.Glyph);
            writer.Write16(layer.Color);
        }
        return writer.ToArray();
    }

    /// <summary>Creates version 1 of a table <c>COLR</c>: glyphs that are graphs.</summary>
    /// <param name="box">The box that clips each glyph, in units of the font, or <see langword="null"/> for none.</param>
    /// <param name="glyphs">Each glyph with its graph.</param>
    public static byte[] CreateGraphs(Rect32? box, params (int Glyph, InventedFont.Paint Paint)[] glyphs)
    {
        glyphs = [.. glyphs.OrderBy(pair => pair.Glyph)];
        var layers = new List<InventedFont.Paint>();
        foreach (var (_, paint) in glyphs)
        {
            FindLayers(paint, layers);
        }

        const int HeaderSize = 34;
        var writer = new Writer();
        writer.Write16(1); // Version
        writer.Write(new byte[12]); // Nothing of version 0
        var offsets = writer.Length;
        writer.Write(new byte[HeaderSize - offsets]);

        // The list of the glyphs, and then their graphs. An offset counts from the start of the list.
        var list = writer.Length;
        writer.Patch32(offsets, list);
        writer.Write32(glyphs.Length);
        foreach (var (glyph, _) in glyphs)
        {
            writer.Write16(glyph);
            writer.Write32(0);
        }
        for (var i = 0; i < glyphs.Length; i++)
        {
            writer.Patch32(list + 4 + 6 * i + 2, writer.Length - list);
            WritePaint(writer, glyphs[i].Paint, layers);
        }

        list = writer.Length;
        writer.Patch32(offsets + 4, list);
        writer.Write32(layers.Count);
        writer.Write(new byte[4 * layers.Count]);
        for (var i = 0; i < layers.Count; i++)
        {
            writer.Patch32(list + 4 + 4 * i, writer.Length - list);
            WritePaint(writer, layers[i], layers);
        }

        if (box is { } clip)
        {
            list = writer.Length;
            writer.Patch32(offsets + 8, list);
            writer.Write([1]); // Format
            writer.Write32(1); // The number of boxes
            writer.Write16(0); // The first glyph
            writer.Write16(0xFFFF); // The last glyph
            writer.Write24(12); // The offset of the box
            writer.Write([1]); // Format
            writer.Write16(clip.Left);
            writer.Write16(clip.Top); // The lower side, because y points up
            writer.Write16(clip.Right);
            writer.Write16(clip.Bottom);
        }
        return writer.ToArray();
    }

    /// <summary>Adds the regions in which the values of graphs change with the axes of a variable font. No value uses them.</summary>
    /// <param name="graphs">What <see cref="CreateGraphs"/> gives.</param>
    /// <param name="axisCount">The number of axes of each region.</param>
    /// <param name="regionCount">The number of regions.</param>
    public static byte[] WithRegions(byte[] graphs, int axisCount, int regionCount)
    {
        var writer = new Writer();
        writer.Write(graphs);
        writer.Patch32(30, graphs.Length); // The offset of what follows, in the header
        writer.Write16(1); // Format
        writer.Write32(12); // The offset of the regions
        writer.Write16(1); // The number of groups of values
        writer.Write32(12 + 4 + 6 * axisCount * regionCount); // The offset of the group
        writer.Write16(axisCount);
        writer.Write16(regionCount);
        writer.Write(new byte[6 * axisCount * regionCount]);
        writer.Write16(0); // The number of values
        writer.Write16(0); // None of them is long.
        writer.Write16(regionCount);
        for (var i = 0; i < regionCount; i++)
        {
            writer.Write16(i);
        }
        return writer.ToArray();
    }

    /// <summary>Gives each group of layers a place in the list of all layers, one after the other.</summary>
    private static void FindLayers(InventedFont.Paint paint, List<InventedFont.Paint> layers)
    {
        switch (paint)
        {
            case InventedFont.Layers group:
                layers.AddRange(group.Paints);
                foreach (var layer in group.Paints)
                {
                    FindLayers(layer, layers);
                }
                break;
            case InventedFont.Shape shape:
                FindLayers(shape.Paint, layers);
                break;
            case InventedFont.Transformed transformed:
                FindLayers(transformed.Paint, layers);
                break;
            case InventedFont.Composite composite:
                FindLayers(composite.Source, layers);
                FindLayers(composite.Backdrop, layers);
                break;
        }
    }

    // What a paint refers to comes after it. The offsets count from its start.
    private static void WritePaint(Writer writer, InventedFont.Paint paint, List<InventedFont.Paint> layers)
    {
        var start = writer.Length;
        switch (paint)
        {
            case InventedFont.Layers group:
                writer.Write([1, (byte)group.Paints.Length]);
                writer.Write32(group.Paints.Length == 0 ? 0 : layers.FindIndex(layer => ReferenceEquals(layer, group.Paints[0])));
                break;

            case InventedFont.Solid solid:
                writer.Write([2]);
                writer.Write16(solid.Color);
                writer.WriteFraction(solid.Alpha);
                break;

            case InventedFont.Linear linear:
                writer.Write([4]);
                writer.Write24(16);
                writer.WritePoint(linear.Point0);
                writer.WritePoint(linear.Point1);
                writer.WritePoint(linear.Point2);
                WriteColors(writer, linear.Stops, linear.Spread);
                break;

            case InventedFont.Radial radial:
                writer.Write([6]);
                writer.Write24(16);
                writer.WritePoint(radial.Center0);
                writer.Write16((int)radial.Radius0);
                writer.WritePoint(radial.Center1);
                writer.Write16((int)radial.Radius1);
                WriteColors(writer, radial.Stops, radial.Spread);
                break;

            case InventedFont.Sweep sweep:
                writer.Write([8]);
                writer.Write24(12);
                writer.WritePoint(sweep.Center);
                writer.WriteFraction(sweep.StartDegrees / 180 - 1);
                writer.WriteFraction(sweep.EndDegrees / 180 - 1);
                WriteColors(writer, sweep.Stops, sweep.Spread);
                break;

            case InventedFont.Shape shape:
                writer.Write([10]);
                writer.Write24(6);
                writer.Write16((int)shape.Glyph);
                WritePaint(writer, shape.Paint, layers);
                break;

            case InventedFont.OtherGlyph other:
                writer.Write([11]);
                writer.Write16((int)other.Glyph);
                break;

            case InventedFont.Transformed transformed:
                writer.Write([12]);
                writer.Write24(7 + 24);
                writer.Write24(7);
                var matrix = transformed.Matrix;
                foreach (var value in (ReadOnlySpan<double>)[matrix.M11, matrix.M12, matrix.M21, matrix.M22, matrix.M31, matrix.M32])
                {
                    writer.Write32((int)Math.Round(value * 65536));
                }
                WritePaint(writer, transformed.Paint, layers);
                break;

            case InventedFont.Composite composite:
                writer.Write([32]);
                writer.Write24(8);
                writer.Write([GetMode(composite.Mode)]);
                writer.Write24(0);
                WritePaint(writer, composite.Source, layers);
                writer.Patch24(start + 5, writer.Length - start);
                WritePaint(writer, composite.Backdrop, layers);
                break;

            default:
                throw new NotSupportedException($"No table for {paint}.");
        }
    }

    private static void WriteColors(Writer writer, (double Offset, int Color, float Alpha)[] stops, GradientSpread spread)
    {
        writer.Write([(byte)(spread switch { GradientSpread.Repeat => 1, GradientSpread.Reflect => 2, _ => 0 })]);
        writer.Write16(stops.Length);
        foreach (var (offset, color, alpha) in stops)
        {
            writer.WriteFraction(offset);
            writer.Write16(color);
            writer.WriteFraction(alpha);
        }
    }

    private static byte GetMode(BlendMode mode) => mode switch
    {
        BlendMode.Clear => 0,
        BlendMode.Source => 1,
        BlendMode.Destination => 2,
        BlendMode.SourceOver => 3,
        BlendMode.DestinationOver => 4,
        BlendMode.SourceIn => 5,
        BlendMode.DestinationIn => 6,
        BlendMode.SourceOut => 7,
        BlendMode.DestinationOut => 8,
        BlendMode.SourceAtop => 9,
        BlendMode.DestinationAtop => 10,
        BlendMode.Xor => 11,
        BlendMode.Plus => 12,
        BlendMode.Screen => 13,
        BlendMode.Overlay => 14,
        BlendMode.Darken => 15,
        BlendMode.Lighten => 16,
        BlendMode.ColorDodge => 17,
        BlendMode.ColorBurn => 18,
        BlendMode.HardLight => 19,
        BlendMode.SoftLight => 20,
        BlendMode.Difference => 21,
        BlendMode.Exclusion => 22,
        BlendMode.Multiply => 23,
        BlendMode.Hue => 24,
        BlendMode.Saturation => 25,
        BlendMode.Color => 26,
        BlendMode.Luminosity => 27,
        _ => throw new NotSupportedException($"No number for {mode}."),
    };

    /// <summary>Writes numbers with the highest byte first.</summary>
    private sealed class Writer
    {
        private readonly List<byte> _data = [];

        public int Length => _data.Count;

        public byte[] ToArray() => [.. _data];

        public void Write(ReadOnlySpan<byte> bytes) => _data.AddRange(bytes);

        public void Write16(int value) => Write([(byte)(value >> 8), (byte)value]);

        public void Write24(int value) => Write([(byte)(value >> 16), (byte)(value >> 8), (byte)value]);

        public void Write32(int value) => Write([(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value]);

        /// <summary>Writes a number from -2 to nearly 2 with 14 bits after the point.</summary>
        public void WriteFraction(double value) => Write16((short)Math.Clamp(Math.Round(value * 16384), short.MinValue, short.MaxValue));

        public void WritePoint(PointF64 point)
        {
            Write16((int)point.X);
            Write16((int)point.Y);
        }

        public void Patch24(int place, int value) => Patch(place, value, 3);

        public void Patch32(int place, int value) => Patch(place, value, 4);

        private void Patch(int place, int value, int count)
        {
            Span<byte> bytes = stackalloc byte[4];
            BinaryPrimitives.WriteInt32BigEndian(bytes, value);
            for (var i = 0; i < count; i++)
            {
                _data[place + i] = bytes[4 - count + i];
            }
        }
    }
}
