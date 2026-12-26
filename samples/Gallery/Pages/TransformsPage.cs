using XenoAtom.Drawing;

namespace Gallery.Pages;

/// <summary>A matrix moves, turns, scales and skews a shape, with its outline and its paint.</summary>
internal sealed class TransformsPage : Page
{
    private static readonly RoundedRectF64 s_petal = new(new RectF64(24, -12, 150, 12), 12);
    private static readonly RoundedRectF64 s_card = new(new RectF64(-50, -34, 50, 34), 10);

    private readonly LinearGradient _paint = new(new(-50, -34), new(50, 34), Colors.Gold, Colors.Tomato);
    private readonly Matrix3x2F64[] _cards =
    [
        Matrix3x2F64.CreateTranslation(470, 138),
        Matrix3x2F64.CreateRotation(Math.PI / 6) * Matrix3x2F64.CreateTranslation(660, 138),
        Matrix3x2F64.CreateScale(1.4, 0.7) * Matrix3x2F64.CreateTranslation(470, 318),
        Matrix3x2F64.CreateSkew(-0.5, 0) * Matrix3x2F64.CreateTranslation(660, 318),
    ];

    private readonly Picture _captions = Captions.Create("Transforms",
        ("The same shape 24 times", 200, 440), ("CreateTranslation", 470, 212), ("CreateRotation", 660, 212), ("CreateScale", 470, 392), ("CreateSkew", 660, 392),
        ("The gradient and the outline belong to the shape", 565, 440));

    public override void Draw(PictureRecorder recorder, double seconds)
    {
        recorder.Draw(_captions);

        for (var i = 0; i < 24; i++)
        {
            // First the rotation around the origin, then the move
            var place = Matrix3x2F64.CreateRotation(i * Math.Tau / 24) * Matrix3x2F64.CreateTranslation(200, 256);
            recorder.FillRoundedRect(s_petal, Color.FromOklch(0.72f, 0.16f, i * 15).WithAlpha(0.7f), place);
        }

        foreach (ref readonly var card in _cards.AsSpan())
        {
            recorder.FillRoundedRect(s_card, _paint, card);
            recorder.StrokeRoundedRect(s_card, new Stroke(5), Color.Parse("#8a2f1c"), card);
        }
    }
}
