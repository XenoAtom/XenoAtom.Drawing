using XenoAtom.Drawing;

namespace Gallery;

/// <summary>Mountains, trees, light and other things that several pages and images show. Random numbers are always the same.</summary>
internal static class Scenery
{
    /// <summary>Creates a range of mountains, which is filled down to a line below it.</summary>
    /// <param name="peaks">The summits and the valleys, from left to right.</param>
    /// <param name="bottom">The lower edge.</param>
    /// <param name="roughness">How far a point between two others can be away from their line, as a part of its length.</param>
    /// <param name="seed">Another number gives other rocks.</param>
    public static GeometryPath CreateRidge(ReadOnlySpan<PointF64> peaks, double bottom, double roughness, int seed)
    {
        var random = new Random(seed);
        var path = new PathBuilder().MoveTo(new(peaks[0].X, bottom)).LineTo(peaks[0]);
        for (var i = 1; i < peaks.Length; i++)
        {
            AddSlope(peaks[i - 1], peaks[i]);
        }
        return path.LineTo(new(peaks[^1].X, bottom)).Close().Build();

        // Moves the middle of a slope up or down, and then does the same with both halves
        void AddSlope(PointF64 from, PointF64 to)
        {
            if (to.X - from.X < 3)
            {
                path.LineTo(to);
                return;
            }
            var x = double.Lerp(from.X, to.X, 0.35 + 0.3 * random.NextDouble());
            var y = double.Lerp(from.Y, to.Y, (x - from.X) / (to.X - from.X)) + (random.NextDouble() - 0.5) * roughness * (to.X - from.X);
            AddSlope(from, new(x, y));
            AddSlope(new(x, y), to);
        }
    }

    /// <summary>Creates a pine with a height of 1, whose trunk stands on the origin.</summary>
    /// <param name="seed">Another number gives other branches.</param>
    public static GeometryPath CreatePine(int seed)
    {
        const int Rows = 13;
        var random = new Random(seed);
        var path = new PathBuilder().MoveTo(new(0, -1));
        for (var i = 1; i <= Rows; i++)
        {
            AddBranch(1, i, isUpward: false);
        }
        path.LinesTo(new(0.018, -0.08), new(0.018, 0), new(-0.018, 0), new(-0.018, -0.08));
        for (var i = Rows; i >= 1; i--)
        {
            AddBranch(-1, i, isUpward: true);
        }
        return path.Close().Build();

        void AddBranch(int side, int row, bool isUpward)
        {
            var share = (double)row / Rows;
            var length = (0.015 + 0.19 * Math.Pow(share, 0.9)) * (0.78 + 0.44 * random.NextDouble());
            PointF64 tip = new(side * length, -1 + 0.93 * share), notch = new(side * length * 0.38, -1 + 0.93 * share - 0.022);
            path.LinesTo(isUpward ? notch : tip, isUpward ? tip : notch);
        }
    }

    /// <summary>Creates light that gets weaker as fast as the eye expects it, so that nobody sees where it ends.</summary>
    public static RadialGradient CreateGlow(PointF64 center, double radius, Color color)
    {
        Span<GradientStop> stops = stackalloc GradientStop[9];
        for (var i = 0; i < stops.Length; i++)
        {
            var offset = i / (stops.Length - 1.0);
            stops[i] = new(offset, color.WithAlpha(color.A * Math.Pow(1 - offset, 3)));
        }
        return new RadialGradient(center, radius, stops);
    }

    /// <summary>Records a balloon with a basket, 104 units wide and 157 high, with the middle of its envelope at the origin.</summary>
    public static Picture CreateBalloon(Color first, Color second)
    {
        var recorder = new PictureRecorder();
        var envelope = GeometryPath.Parse("M-13 72C-20 46-52 30-52-8A52 52 0 0 1 52-8C52 30 20 46 13 72Z");
        for (var i = 0; i < 4; i++)
        {
            // Narrower and narrower, so that the stripes look round
            recorder.Fill(envelope, i % 2 == 0 ? first : second, Matrix3x2F64.CreateScale(1 - i * 0.27, 1));
        }
        recorder.Fill(envelope, new RadialGradient(new(-18, -28), 95, [new(0, Colors.White.WithAlpha(0.35)), new(0.4, Colors.White.WithAlpha(0)), new(1, Color.Parse("#1a1040").WithAlpha(0.45))]));
        recorder.StrokeLine(new(-11, 72), new(-8, 84), new Stroke(1), Color.Parse("#5b3a29"));
        recorder.StrokeLine(new(11, 72), new(8, 84), new Stroke(1), Color.Parse("#5b3a29"));
        recorder.FillRoundedRect(new RoundedRectF64(new RectF64(-10, 83, 10, 97), topLeft: 1, topRight: 1, bottomRight: 4, bottomLeft: 4), Color.Parse("#8a5a3b"));
        recorder.FillRect(new RectF64(-10.5, 83, 10.5, 86), Color.Parse("#b98050"));
        return recorder.Finish();
    }

    /// <summary>Records a van that drives to the right, 80 units wide and 44 high, with the middle at the origin.</summary>
    public static Picture CreateVan()
    {
        var recorder = new PictureRecorder();
        recorder.Fill(VanBody, new LinearGradient(new(0, -22), new(0, 16), [new(0, Color.Parse("#fff3dc")), new(0.52, Color.Parse("#fff3dc")), new(0.52, Palette.Coral), new(1, Color.Parse("#e84f5c"))]));
        foreach (var left in (ReadOnlySpan<double>)[-33, -13, 7])
        {
            recorder.FillRoundedRect(new RoundedRectF64(RectF64.FromSize(left, -15, 16, 11), 2.5), Color.Parse("#2c4a7c"));
        }
        recorder.Fill(GeometryPath.Parse("M26-15h3.5l6 11H26z"), Color.Parse("#2c4a7c"));
        recorder.FillEllipse(RectF64.FromSize(34, 2, 5, 5), Palette.Amber);
        foreach (var center in (ReadOnlySpan<double>)[-22, 22])
        {
            recorder.FillEllipse(RectF64.FromSize(center - 8, 8, 16, 16), Palette.Ink);
            recorder.FillEllipse(RectF64.FromSize(center - 3.5, 12.5, 7, 7), Color.Parse("#d9deee"));
        }
        return recorder.Finish();
    }

    /// <summary>Gets the outline of the van, without its wheels.</summary>
    public static GeometryPath VanBody { get; } = GeometryPath.Parse("M-33-22H28C32-22 34-19 40-3V12A4 4 0 0 1 36 16H-36A4 4 0 0 1-40 12V-15A7 7 0 0 1-33-22Z");
}
