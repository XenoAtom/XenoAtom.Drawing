namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>The pictures of site/docs/layers.md.</summary>
internal static class LayerPictures
{
    /// <summary>Draws them all.</summary>
    /// <param name="write">Writes a picture with a name, a width and a height. The last number says how many times larger its pixels are in the file.</param>
    public static void Write(Action<string, int, int, Action<PictureRecorder>, int> write)
    {
        write("layers.png", 400, 150, DrawOpacities, 1);
        write("seams.png", 100, 40, DrawSeams, 6);
    }

    // The same two shapes, with an opacity for each of them and with one for both.
    private static void DrawOpacities(PictureRecorder recorder)
    {
        recorder.FillRect(new(0, 0, 400, 150), Colors.White);
        AddShapes(0.5f, 40);
        using (recorder.Layer(0.5f))
        {
            AddShapes(1, 230);
        }

        void AddShapes(float opacity, double left)
        {
            recorder.FillEllipse(RectF64.FromSize(left, 20, 80, 80), Colors.Red.WithAlpha(opacity));
            recorder.FillRect(RectF64.FromSize(left + 45, 55, 80, 75), Colors.Blue.WithAlpha(opacity));
        }
    }

    // Two shapes that share a slanted edge, on a dark ground: with a seam, and without it.
    private static void DrawSeams(PictureRecorder recorder)
    {
        var left = new PathBuilder().AddPolygon(new(4, 4), new(30, 4), new(20, 36), new(4, 36)).Build();
        var right = new PathBuilder().AddPolygon(new(30, 4), new(46, 4), new(46, 36), new(20, 36)).Build();
        recorder.FillRect(new(0, 0, 100, 40), Colors.Black);
        AddShapes(Matrix3x2F64.Identity);
        using (recorder.Layer(new LayerOptions { IsSeamless = true }))
        {
            AddShapes(Matrix3x2F64.CreateTranslation(50, 0));
        }

        void AddShapes(in Matrix3x2F64 place)
        {
            recorder.Fill(left, Colors.Gold, place);
            recorder.Fill(right, Colors.Orange, place);
        }
    }
}
