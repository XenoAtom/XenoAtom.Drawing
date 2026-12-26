using System.Runtime.InteropServices;
using XenoAtom.Drawing;

namespace Gallery.Pages;

/// <summary>Several shapes that are drawn as one: with an opacity, without seams, and mixed with what is below them.</summary>
internal sealed class LayersPage : Page
{
    private static readonly BlendMode[] s_modes =
    [
        BlendMode.Multiply, BlendMode.Screen, BlendMode.Overlay, BlendMode.Darken, BlendMode.Lighten, BlendMode.ColorDodge,
        BlendMode.ColorBurn, BlendMode.HardLight, BlendMode.SoftLight, BlendMode.Difference, BlendMode.Color, BlendMode.Luminosity,
    ];

    private readonly Bitmap _photo = SampleImages.Landscape;
    private readonly SweepGradient _wheel = new(new(56, 38), [new(0, Colors.Red), new(0.17, Colors.Yellow), new(0.33, Colors.Lime), new(0.5, Colors.Aqua), new(0.67, Colors.Blue), new(0.83, Colors.Magenta), new(1, Colors.Red)]);
    private readonly GeometryPath[] _fan = CreateFan(new PointF64(0, 0), radius: 64, count: 12);
    private readonly Picture _captions = CreateCaptions();

    public override void Draw(PictureRecorder recorder, double seconds)
    {
        recorder.Draw(_captions);

        // Each shape is transparent for itself, or all of them together
        DrawCircles(recorder, 110, 0.5f);
        using (recorder.Layer(0.5f))
        {
            DrawCircles(recorder, 300, 1);
        }

        // Neighbors with a common edge
        DrawFan(recorder, 500);
        using (recorder.Layer(new LayerOptions { IsSeamless = true }))
        {
            DrawFan(recorder, 690);
        }

        for (var i = 0; i < s_modes.Length; i++)
        {
            var cell = RectF64.FromSize(32 + i % 6 * 125, 262 + i / 6 * 108, 112, 76);

            // The layer around both keeps the mode from the rest of the page
            using (recorder.Clip(new RoundedRectF64(cell, 8)))
            using (recorder.Layer(1))
            {
                recorder.DrawImage(_photo, cell);
                using (recorder.Layer(new LayerOptions { BlendMode = s_modes[i] }))
                {
                    recorder.FillEllipse(new RectF64(24, 6, 88, 70), _wheel, Matrix3x2F64.CreateTranslation(cell.Left, cell.Top));
                }
            }
        }
    }

    private static void DrawCircles(PictureRecorder recorder, double center, float opacity)
    {
        recorder.FillEllipse(RectF64.FromSize(center - 40, 76, 80, 80), Colors.Tomato.WithAlpha(opacity));
        recorder.FillEllipse(RectF64.FromSize(center - 62, 116, 80, 80), Colors.Gold.WithAlpha(opacity));
        recorder.FillEllipse(RectF64.FromSize(center - 18, 116, 80, 80), Colors.DodgerBlue.WithAlpha(opacity));
    }

    private void DrawFan(PictureRecorder recorder, double center)
    {
        foreach (var part in _fan)
        {
            recorder.Fill(part, Color.Parse("#2f3e6e"), Matrix3x2F64.CreateTranslation(center, 138));
        }
    }

    private static GeometryPath[] CreateFan(PointF64 center, double radius, int count)
    {
        var parts = new GeometryPath[count];
        for (var i = 0; i < count; i++)
        {
            parts[i] = new PathBuilder().AddPolygon(center, At(i), At(i + 1)).Build();
        }
        return parts;

        PointF64 At(int i) => new(center.X + radius * Math.Cos((i % count + 0.3) * Math.Tau / count), center.Y + radius * Math.Sin((i % count + 0.3) * Math.Tau / count));
    }

    private static Picture CreateCaptions()
    {
        var captions = new List<(string, double, double)>
        {
            ("Each circle with 0.5", 110, 212), ("Layer(0.5f)", 300, 212), ("Seams between neighbors", 500, 212), ("LayerOptions.IsSeamless", 690, 212),
        };
        for (var i = 0; i < s_modes.Length; i++)
        {
            captions.Add((s_modes[i].ToString(), 88 + i % 6 * 125, 341 + i / 6 * 108));
        }
        return Captions.Create("Layers and blend modes", CollectionsMarshal.AsSpan(captions));
    }
}
