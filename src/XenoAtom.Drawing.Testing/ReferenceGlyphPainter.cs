using System.Numerics;

namespace XenoAtom.Drawing.Testing;

/// <summary>
/// Draws a painting of a glyph in the slowest and most obvious way: exact coverage for each clip, and the color of a fill at the center of
/// each pixel. Everything happens in linear light, with colors that are multiplied by their alpha.
/// </summary>
/// <param name="pixels">The pixels to draw.</param>
/// <param name="matrix">Goes from the space of the glyph to the pixels.</param>
/// <param name="textColor">The color of the text.</param>
public sealed class ReferenceGlyphPainter(Rect32 pixels, Matrix3x2F64 matrix, Color textColor) : IGlyphPainter
{
    private readonly Stack<Matrix3x2F64> _transforms = new([matrix]);
    private readonly Stack<Layer> _layers = new([new Layer(pixels)]);
    private readonly Stack<string> _open = [];

    /// <summary>Gets the color of a pixel.</summary>
    public Color this[int x, int y]
    {
        get
        {
            Check(_open.Count == 0, "Something was pushed that has no pop.");
            return Color.FromPremultiplied(_layers.Peek().Colors[(y - pixels.Top) * pixels.Width + x - pixels.Left]);
        }
    }

    /// <summary>Gets the number of fills and bitmaps.</summary>
    public int DrawCount { get; private set; }

    /// <summary>Gets how deep the pushes went.</summary>
    public int LargestDepth { get; private set; }

    /// <inheritdoc />
    public void PushTransform(in Matrix3x2F64 matrix)
    {
        Push("transform");
        _transforms.Push(matrix * _transforms.Peek());
    }

    /// <inheritdoc />
    public void PopTransform()
    {
        Pop("transform");
        _transforms.Pop();
    }

    /// <inheritdoc />
    public void PushClip(GeometryPath outline)
    {
        Push("clip");
        var recorder = new LineRecorder();
        PathFlattener.Flatten(outline, _transforms.Peek(), 1e-4, ref recorder);
        var rasterizer = new ReferenceRasterizer();
        foreach (var (points, _) in recorder.Contours)
        {
            rasterizer.AddContour(points);
        }
        var coverage = rasterizer.Rasterize(pixels, FillRule.NonZero);
        var clips = _layers.Peek().Clips;
        var clip = (double[])clips.Peek().Clone();
        for (var i = 0; i < clip.Length; i++)
        {
            clip[i] *= coverage[pixels.Left + i % pixels.Width, pixels.Top + i / pixels.Width];
        }
        clips.Push(clip);
    }

    /// <inheritdoc />
    public void PushClip(RectF64 rect) => PushClip(new PathBuilder().AddRect(rect).Build());

    /// <inheritdoc />
    public void PopClip()
    {
        Pop("clip");
        _layers.Peek().Clips.Pop();
    }

    /// <inheritdoc />
    public void PushGroup()
    {
        Push("group");
        _layers.Push(new Layer(pixels));
    }

    /// <inheritdoc />
    public void PopGroup(BlendMode mode)
    {
        Pop("group");
        var group = _layers.Pop();
        Blend(i => group.Colors[i], mode);
    }

    /// <inheritdoc />
    public void Fill(GlyphColor color)
    {
        DrawCount++;
        var value = color.Resolve(textColor).ToPremultiplied();
        Blend(_ => value, BlendMode.SourceOver);
    }

    /// <inheritdoc />
    public void FillLinear(PointF64 start, PointF64 end, in GlyphColorLine colors)
    {
        var way = end - start;
        Check(way.LengthSquared > 0, "The gradient has no direction.");
        Fill(point => SizeF64.Dot(point - start, way) / way.LengthSquared, colors);
    }

    /// <inheritdoc />
    public void FillRadial(PointF64 startCenter, double startRadius, PointF64 endCenter, double endRadius, in GlyphColorLine colors)
    {
        Check(startRadius >= 0 && endRadius >= 0, "A radius is negative.");
        var way = endCenter - startCenter;
        var growth = endRadius - startRadius;
        Fill(FindCircle, colors);

        // The largest t with a circle around start + way * t that goes through the point, and has a positive radius.
        double FindCircle(PointF64 point)
        {
            var toPoint = point - startCenter;
            double a = way.LengthSquared - growth * growth, b = SizeF64.Dot(toPoint, way) + startRadius * growth, c = toPoint.LengthSquared - startRadius * startRadius;
            if (a == 0)
            {
                return b == 0 ? double.NaN : Accept(c / (2 * b));
            }
            var root = Math.Sqrt(b * b - a * c);
            double first = (b + root) / a, second = (b - root) / a;
            var largest = Accept(Math.Max(first, second));
            return double.IsNaN(largest) ? Accept(Math.Min(first, second)) : largest;
        }

        double Accept(double t) => double.IsFinite(t) && startRadius + growth * t > 0 ? t : double.NaN;
    }

    /// <inheritdoc />
    public void FillSweep(PointF64 center, double startAngle, double endAngle, in GlyphColorLine colors)
    {
        Check(startAngle != endAngle, "The gradient has no angle.");
        Fill(point =>
        {
            var angle = Math.Atan2(point.Y - center.Y, point.X - center.X);
            return ((angle < 0 ? angle + 2 * Math.PI : angle) - startAngle) / (endAngle - startAngle);
        }, colors);
    }

    /// <inheritdoc />
    public void DrawBitmap(in GlyphBitmap bitmap)
    {
        // The nearest pixel is enough here.
        Check(bitmap.Format == GlyphBitmapFormat.PremultipliedBgra8, "This painter reads no files.");
        DrawCount++;
        var data = bitmap.Data.ToArray();
        var (size, bounds) = (bitmap.Size, bitmap.Bounds);
        var toBitmap = Invert(_transforms.Peek());
        Blend(i =>
        {
            var point = toBitmap.Transform(GetCenter(i));
            if (!bounds.Contains(point))
            {
                return default;
            }

            // The division can round up to 1 for a point that is just inside.
            var x = Math.Min((int)((point.X - bounds.Left) / bounds.Width * size.Width), size.Width - 1);
            var y = Math.Min((int)((point.Y - bounds.Top) / bounds.Height * size.Height), size.Height - 1);
            var pixel = data.AsSpan((y * size.Width + x) * 4, 4);
            var alpha = pixel[3] / 255f;
            return alpha == 0 ? default : Color.FromSrgbF32(pixel[2] / 255f / alpha, pixel[1] / 255f / alpha, pixel[0] / 255f / alpha, alpha).ToPremultiplied();
        }, BlendMode.SourceOver);
    }

    // Fills with a color for each offset. NaN is a place without a color.
    private void Fill(Func<PointF64, double> getOffset, in GlyphColorLine colors)
    {
        DrawCount++;
        var stops = colors.Stops.ToArray();
        var spread = colors.Spread;
        Check(stops.Length > 0, "There are no colors.");
        for (var i = 1; i < stops.Length; i++)
        {
            Check(stops[i - 1].Offset <= stops[i].Offset, "The stops are not in order.");
        }
        Check(spread == GradientSpread.Pad || stops[0].Offset < stops[^1].Offset, "A gradient that repeats has no length.");
        var toSpace = Invert(_transforms.Peek());
        Blend(i => GetColor(getOffset(toSpace.Transform(GetCenter(i)))), BlendMode.SourceOver);

        Vector4 GetColor(double offset)
        {
            if (double.IsNaN(offset))
            {
                return default;
            }
            double first = stops[0].Offset, length = stops[^1].Offset - first;
            if (spread != GradientSpread.Pad)
            {
                var part = (offset - first) / length;
                var turn = Math.Floor(part);
                part -= turn;
                // The end of each repetition belongs to it: with stops from 0 to 1, the next ones are for (1, 2] and (2, 3].
                if (spread == GradientSpread.Repeat && part == 0 && turn > 0)
                {
                    offset = stops[^1].Offset;
                }
                else
                {
                    offset = first + length * (spread == GradientSpread.Reflect && turn % 2 != 0 ? 1 - part : part);
                }
            }

            var next = Array.FindIndex(stops, stop => stop.Offset > offset);
            if (next <= 0)
            {
                return stops[next == 0 ? 0 : ^1].Color.Resolve(textColor).ToPremultiplied();
            }
            var (from, to) = (stops[next - 1], stops[next]);
            return Vector4.Lerp(from.Color.Resolve(textColor).ToPremultiplied(), to.Color.Resolve(textColor).ToPremultiplied(), (float)((offset - from.Offset) / (to.Offset - from.Offset)));
        }
    }

    // Coverage and blending are two things: a clip that covers a part of the pixel leaves the rest as it was.
    private void Blend(Func<int, Vector4> getSource, BlendMode mode)
    {
        var layer = _layers.Peek();
        var clip = layer.Clips.Peek();
        for (var i = 0; i < layer.Colors.Length; i++)
        {
            if (clip[i] > 0)
            {
                layer.Colors[i] = Vector4.Lerp(layer.Colors[i], Blend(getSource(i), layer.Colors[i], mode), (float)clip[i]);
            }
        }
    }

    private static Vector4 Blend(Vector4 source, Vector4 destination, BlendMode mode)
    {
        float s = source.W, d = destination.W;
        var (sourcePart, destinationPart) = mode switch
        {
            BlendMode.Clear => (0f, 0f),
            BlendMode.Source => (1, 0),
            BlendMode.Destination => (0, 1),
            BlendMode.SourceOver => (1, 1 - s),
            BlendMode.DestinationOver => (1 - d, 1),
            BlendMode.SourceIn => (d, 0),
            BlendMode.DestinationIn => (0, s),
            BlendMode.SourceOut => (1 - d, 0),
            BlendMode.DestinationOut => (0, 1 - s),
            BlendMode.SourceAtop => (d, 1 - s),
            BlendMode.DestinationAtop => (1 - d, s),
            BlendMode.Xor => (1 - d, 1 - s),
            BlendMode.Plus => (1, 1),
            BlendMode.Multiply or BlendMode.SoftLight => (1 - d, 1 - s),
            _ => throw new NotSupportedException($"This painter has no {mode}."),
        };
        var result = source * sourcePart + destination * destinationPart;
        if (mode == BlendMode.Multiply)
        {
            result += source * destination;
        }
        else if (mode == BlendMode.SoftLight && s > 0 && d > 0)
        {
            // The formula has the colors without their alpha. What both cover gets the mixed color.
            Vector4 a = source / s, b = destination / d;
            result += s * d * new Vector4(MixSoftLight(a.X, b.X), MixSoftLight(a.Y, b.Y), MixSoftLight(a.Z, b.Z), 1);
        }
        return Vector4.Min(result, new(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity, 1));
    }

    // As the W3C has it in Compositing and Blending Level 1, but in linear light.
    private static float MixSoftLight(float source, float destination)
    {
        if (source <= 0.5f)
        {
            return destination - (1 - 2 * source) * destination * (1 - destination);
        }
        var light = destination <= 0.25f ? ((16 * destination - 12) * destination + 4) * destination : MathF.Sqrt(destination);
        return destination + (2 * source - 1) * (light - destination);
    }

    private PointF64 GetCenter(int index) => new(pixels.Left + index % pixels.Width + 0.5, pixels.Top + index / pixels.Width + 0.5);

    private static Matrix3x2F64 Invert(in Matrix3x2F64 matrix)
    {
        Check(matrix.TryInvert(out var result), "A transform has no inverse.");
        return result;
    }

    private void Push(string name)
    {
        _open.Push(name);
        LargestDepth = Math.Max(LargestDepth, _open.Count);
    }

    private void Pop(string name) => Check(_open.TryPop(out var last) && last == name, $"The last push is not a {name}.");

    private static void Check(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    private sealed class Layer
    {
        public Layer(Rect32 pixels)
        {
            Colors = new Vector4[pixels.Width * pixels.Height];
            var everything = new double[Colors.Length];
            Array.Fill(everything, 1);
            Clips = new([everything]);
        }

        public Vector4[] Colors { get; }

        // The coverage of all clips of this group together.
        public Stack<double[]> Clips { get; }
    }
}
