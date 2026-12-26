using XenoAtom.Drawing;

namespace Gallery.Pages;

/// <summary>All blend modes: what happens where a layer lies on something else.</summary>
internal sealed class BlendModesPage : Page
{
    private const double CellWidth = 94;
    private const double CellHeight = 74;

    private static readonly BlendMode[] s_modes = Enum.GetValues<BlendMode>();
    private static readonly int s_firstMix = Array.IndexOf(s_modes, BlendMode.Plus);

    private readonly GeometryPath _heart = GeometryPath.Parse("M0 46C-68 4-52-46-24-46C-10-46-3-37 0-28C3-37 10-46 24-46C52-46 68 4 0 46Z");
    private readonly Picture _squares = CreateSquares();

    // A bitmap as large as the cells, so that no image is scaled
    private readonly Bitmap _photo = SampleImages.Landscape;
    private readonly SweepGradient _wheel = new(PointF64.Zero, Palette.Hues);
    private readonly Picture _captions = CreateCaptions();

    public override void Draw(PictureRecorder recorder, double seconds)
    {
        recorder.Draw(_captions);
        for (var i = 0; i < s_modes.Length; i++)
        {
            var (left, top) = GetPlace(i);
            var cell = RectF64.FromSize(left, top, CellWidth, CellHeight);
            using (recorder.Clip(new RoundedRectF64(cell, 9)))
            {
                recorder.Draw(_squares, Matrix3x2F64.CreateTranslation(left, top));

                // The layer around both keeps the mode from the rest of the page
                using (recorder.Layer(1))
                {
                    if (i < s_firstMix)
                    {
                        // What stays of the heart, which was there first, and of the circle
                        recorder.Fill(_heart, Palette.Indigo, Matrix3x2F64.CreateScale(0.62) * Matrix3x2F64.CreateTranslation(left + 36, top + 37));
                        using (recorder.Layer(new LayerOptions { BlendMode = s_modes[i] }))
                        {
                            recorder.FillEllipse(GetCircle(new(left + 60, top + 39), 23), Palette.Amber);
                        }
                    }
                    else
                    {
                        recorder.DrawImage(_photo, RectF64.FromSize(left - 8, top, 111, CellHeight));
                        using (recorder.Layer(new LayerOptions { BlendMode = s_modes[i] }))
                        {
                            recorder.FillEllipse(GetCircle(PointF64.Zero, 30), _wheel, Matrix3x2F64.CreateTranslation(left + CellWidth / 2, top + CellHeight / 2));
                        }
                    }
                }
            }
        }
    }

    private static (double Left, double Top) GetPlace(int index) => (32 + index % 7 * 107, 80 + index / 7 * 101);

    private static Picture CreateCaptions()
    {
        var captions = new (string, double, double)[s_modes.Length];
        for (var i = 0; i < captions.Length; i++)
        {
            var (left, top) = GetPlace(i);
            captions[i] = ($"`{s_modes[i]}`", left + CellWidth / 2, top + CellHeight + 4);
        }
        return Captions.Create("Blend modes", "What becomes of a heart and a circle that is drawn on it, and of the colors of a photo below a wheel", captions);
    }

    private static Picture CreateSquares()
    {
        const double Size = 9.4;
        var recorder = new PictureRecorder();
        recorder.FillRect(new RectF64(0, 0, CellWidth, CellHeight), Colors.White);
        for (var i = 0; i < 80; i++)
        {
            if ((i % 10 + i / 10) % 2 == 0)
            {
                recorder.FillRect(RectF64.FromSize(i % 10 * Size, i / 10 * Size, Size, Size), Color.Parse("#e6e9f4"));
            }
        }
        return recorder.Finish();
    }
}
