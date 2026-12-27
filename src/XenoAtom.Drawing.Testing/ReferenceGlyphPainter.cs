using System.Numerics;

namespace XenoAtom.Drawing.Testing;

/// <summary>
/// Draws a painting of a glyph in the slowest and most obvious way: exact coverage for each clip, and the color of a fill at the center of
/// each pixel. Colors are multiplied by their alpha before anything is mixed. Gradients change in linear light, and what is drawn is blended in
/// linear light or with the numbers of sRGB, as the frame does it.
/// </summary>
/// <param name="pixels">The pixels to draw.</param>
/// <param name="matrix">Goes from the space of the glyph to the pixels.</param>
/// <param name="textColor">The color of the text.</param>
/// <param name="isEncoded">Whether the frame blends encoded numbers.</param>
/// <param name="isDisplayP3">Whether the encoded numbers use Display P3 primaries instead of sRGB.</param>
public sealed class ReferenceGlyphPainter(Rect32 pixels, Matrix3x2F64 matrix, Color textColor, bool isEncoded = false, bool isDisplayP3 = false) : IGlyphPainter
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
            return Color.FromPremultiplied(ToLight(_layers.Peek().Colors[(y - pixels.Top) * pixels.Width + x - pixels.Left], isEncoded, isDisplayP3));
        }
    }

    /// <summary>Gets the numbers that a frame blends.</summary>
    /// <param name="light">Linear light, multiplied by the alpha.</param>
    /// <param name="isEncoded">Whether the frame blends encoded numbers.</param>
    /// <param name="isDisplayP3">Whether the encoded numbers use Display P3 primaries instead of sRGB.</param>
    /// <returns>The numbers, multiplied by the alpha.</returns>
    public static Vector4 ToNumbers(Vector4 light, bool isEncoded, bool isDisplayP3 = false)
    {
        if (!isEncoded || light.W == 0)
        {
            return light;
        }
        if (isDisplayP3)
        {
            double lr = light.X / light.W, lg = light.Y / light.W, lb = light.Z / light.W;
            double pr = 0.8224619687 * lr + 0.1775380313 * lg;
            double pg = 0.0331941988 * lr + 0.9668058012 * lg;
            double pb = 0.0170826307 * lr + 0.0723974407 * lg + 0.9105199286 * lb;
            return new Vector4(new Vector3(Encode(pr), Encode(pg), Encode(pb)) * light.W, light.W);
        }
        var (r, g, b) = Color.FromPremultiplied(light).ToEncodedSrgb();
        return new Vector4(new Vector3(r, g, b) * light.W, light.W);

        static float Encode(double value)
        {
            var abs = Math.Abs(value);
            var encoded = abs <= 0.0031308 ? abs * 12.92 : 1.055 * Math.Pow(abs, 1.0 / 2.4) - 0.055;
            return (float)Math.CopySign(encoded, value);
        }
    }

    /// <summary>Gets the light of the numbers that a frame blends: the inverse of <see cref="ToNumbers"/>.</summary>
    public static Vector4 ToLight(Vector4 numbers, bool isEncoded, bool isDisplayP3 = false)
        => !isEncoded || numbers.W == 0 ? numbers
            : isDisplayP3 ? Color.FromDisplayP3(numbers.X / numbers.W, numbers.Y / numbers.W, numbers.Z / numbers.W, numbers.W).ToPremultiplied()
            : Color.FromEncodedSrgb(numbers.X / numbers.W, numbers.Y / numbers.W, numbers.Z / numbers.W, numbers.W).ToPremultiplied();

    /// <summary>Gets the number of fills and bitmaps.</summary>
    public int DrawCount { get; private set; }

    /// <summary>Gets how deep the pushes went.</summary>
    public int LargestDepth { get; private set; }

    /// <inheritdoc />
    public void PushTransform(in Matrix3x2F64 transform)
    {
        Push("transform");
        _transforms.Push(transform * _transforms.Peek());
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
        BlendNumbers(i => group.Colors[i], mode);
    }

    /// <inheritdoc />
    public void Fill(GlyphColor color)
    {
        DrawCount++;
        var value = color.Resolve(textColor).ToPremultiplied();
        Draw(_ => value);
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
        Check(bitmap.Format == GlyphBitmapFormat.Bgra8PremultipliedEncoded, "This painter reads no files.");
        DrawCount++;
        var data = bitmap.Data.ToArray();
        var (size, bounds) = (bitmap.Size, bitmap.Bounds);
        var toBitmap = Invert(_transforms.Peek());
        Draw(i =>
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
            return alpha == 0 ? default : Color.FromEncodedSrgb(pixel[2] / 255f / alpha, pixel[1] / 255f / alpha, pixel[0] / 255f / alpha, alpha).ToPremultiplied();
        });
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
        Draw(i => GetColor(getOffset(toSpace.Transform(GetCenter(i)))));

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

    // Draws linear light over what is there.
    private void Draw(Func<int, Vector4> getLight) => BlendNumbers(i => ToNumbers(getLight(i), isEncoded, isDisplayP3), BlendMode.SourceOver);

    // Coverage and blending are two things: a clip that covers a part of the pixel leaves the rest as it was.
    private void BlendNumbers(Func<int, Vector4> getSource, BlendMode mode)
    {
        var layer = _layers.Peek();
        var clip = layer.Clips.Peek();
        for (var i = 0; i < layer.Colors.Length; i++)
        {
            if (clip[i] > 0)
            {
                layer.Colors[i] = Vector4.Lerp(layer.Colors[i], ReferenceBlender.Blend(getSource(i), layer.Colors[i], mode), (float)clip[i]);
            }
        }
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
