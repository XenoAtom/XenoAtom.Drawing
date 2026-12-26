using XenoAtom.Drawing;

namespace Gallery.Pages;

/// <summary>A page that changes in each frame. Only numbers change: the paths are made once, so recording a frame allocates nothing.</summary>
internal sealed class AnimationPage : Page
{
    private readonly GeometryPath _petal = GeometryPath.Parse("M0 0C26-22 30-58 0-84C-30-58-26-22 0 0Z");
    private readonly GeometryPath _track = new PathBuilder().AddEllipse(new RectF64(-70, -70, 70, 70)).Build();
    private readonly LinearGradient _night = new(new(0, 0), new(0, Height), Color.Parse("#171c3f"), Color.Parse("#3b2a5e"));
    private readonly Stroke _dashes = new(5) { Dashes = [22, 14], Cap = LineCap.Round };

    // The page draws this image in each frame, and only its content changes
    private readonly ImageSlot _cat = new(SampleImages.Cat.Size);

    public override bool IsAnimated => true;

    public override Color Background { get; } = Color.Parse("#171c3f");

    public override void Draw(PictureRecorder recorder, double seconds)
    {
        recorder.FillRect(new RectF64(0, 0, Width, Height), _night);

        // Bars that move as a wave
        for (var i = 0; i < 40; i++)
        {
            var height = Math.Max(11, 50 + 34 * Math.Sin(i * 0.33 + seconds * 2.1) + 20 * Math.Sin(i * 0.71 - seconds * 3.4));
            var bar = RectF64.FromSize(24 + i * 19, 474 - height, 11, height);
            recorder.FillRoundedRect(new RoundedRectF64(bar, 5.5), Color.FromOklch(0.75, 0.14, 200 + i * 4));
        }

        // A flower that turns, and whose petals breathe
        for (var i = 0; i < 10; i++)
        {
            var size = 1.15 + 0.2 * Math.Sin(seconds * 1.8 + i * Math.Tau / 5);
            var place = Matrix3x2F64.CreateScale(size) * Matrix3x2F64.CreateRotation(i * Math.Tau / 10 + seconds * 0.4) * Matrix3x2F64.CreateTranslation(400, 184);
            recorder.Fill(_petal, Color.FromOklch(0.72, 0.18, 340 + i * 9).WithAlpha(0.72), place);
        }
        recorder.FillEllipse(new RectF64(382, 166, 418, 202), Colors.Gold);

        // Dashes that run around a circle
        var left = Matrix3x2F64.CreateTranslation(140, 184);
        recorder.Stroke(_track, _dashes with { DashOffset = -seconds * 60 }, Colors.DeepSkyBlue, left);
        recorder.FillEllipse(RectF64.FromSize(-22, -22, 44, 44), Colors.DeepSkyBlue.WithAlpha(0.55 + 0.4 * Math.Sin(seconds * 4)), left);

        // Three moons around a planet with a cat that blinks
        PointF64 center = new(660, 184);
        recorder.FillEllipse(RectF64.FromSize(center.X - 26, center.Y - 26, 52, 52), Colors.Orange);
        _cat.SetContent(seconds % 2.6 < 0.2 ? SampleImages.SleepyCat : SampleImages.Cat);
        recorder.DrawImage(_cat, RectF64.FromSize(center.X - 16.5, center.Y - 12, 33, 24), new ImageOptions { Filter = ImageFilter.Nearest });
        for (var i = 0; i < 3; i++)
        {
            var radius = 46 + i * 20;
            recorder.StrokeEllipse(RectF64.FromSize(center.X - radius, center.Y - radius, radius * 2, radius * 2), new Stroke(1), Colors.White.WithAlpha(0.25));
            var (sin, cos) = Math.SinCos(seconds * (2.2 - i * 0.6) + i * 2);
            recorder.FillEllipse(RectF64.FromSize(center.X + cos * radius - 7, center.Y + sin * radius - 7, 14, 14), Color.FromOklch(0.85, 0.1, 90 + i * 100));
        }
    }
}
