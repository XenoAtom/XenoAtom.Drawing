using XenoAtom.Drawing;

namespace Gallery.Pages;

/// <summary>Colors that change along a line, from a center, and around a point.</summary>
internal sealed class GradientsPage : Page
{
    private static readonly GradientStop[] s_rainbow =
        [new(0, Colors.Tomato), new(0.2, Colors.Orange), new(0.4, Colors.Gold), new(0.6, Colors.LightSeaGreen), new(0.8, Colors.DodgerBlue), new(1, Colors.MediumSlateBlue)];

    // The points of a gradient are in the space of the shape
    private readonly LinearGradient _linear = new(new(32, 80), new(198, 210), s_rainbow);
    private readonly RadialGradient _radial = new(new(323, 145), 65, [new(0, Colors.Gold), new(0.55, Colors.Tomato), new(1, Colors.MediumVioletRed)]);
    private readonly RadialGradient _ball = new(new(489, 118), 4, new(513, 145), 66, Colors.White, Colors.DodgerBlue);
    private readonly SweepGradient _sweep = new(new(703, 145), // It ends with the color of its start, so that no edge can be seen there
        [new(0, Colors.Tomato), new(0.17, Colors.Orange), new(0.33, Colors.Gold), new(0.5, Colors.LightSeaGreen), new(0.67, Colors.DodgerBlue), new(0.83, Colors.MediumSlateBlue), new(1, Colors.Tomato)]);

    private readonly LinearGradient[] _spreads =
    [
        CreateStripe(262, GradientSpread.Pad), CreateStripe(302, GradientSpread.Repeat), CreateStripe(342, GradientSpread.Reflect),
    ];

    private readonly LinearGradient[] _interpolations =
    [
        CreateMix(ColorInterpolation.Oklab), CreateMix(ColorInterpolation.EncodedSrgb), CreateMix(ColorInterpolation.Linear),
    ];

    private readonly Picture _captions = Captions.Create("Gradients",
        ("LinearGradient", 115, 218), ("RadialGradient", 323, 218), ("between two circles", 513, 218), ("SweepGradient", 703, 218),
        ("Spread: Pad", 82, 268), ("Repeat", 82, 308), ("Reflect", 82, 348),
        ("Interpolation: Oklab", 92, 398), ("EncodedSrgb", 92, 428), ("Linear", 92, 458));

    public override void Draw(PictureRecorder recorder, double seconds)
    {
        recorder.Draw(_captions);

        recorder.FillRoundedRect(new RoundedRectF64(new RectF64(32, 80, 198, 210), 16), _linear);
        recorder.FillEllipse(new RectF64(258, 80, 388, 210), _radial);
        recorder.FillEllipse(new RectF64(448, 80, 578, 210), _ball);
        recorder.FillEllipse(new RectF64(638, 80, 768, 210), _sweep);

        for (var i = 0; i < 3; i++)
        {
            recorder.FillRoundedRect(new RoundedRectF64(RectF64.FromSize(160, 262 + i * 40, 608, 28), 8), _spreads[i]);
            recorder.FillRoundedRect(new RoundedRectF64(RectF64.FromSize(160, 394 + i * 30, 608, 24), 8), _interpolations[i]);
        }
    }

    // The start and the end are in the middle of a longer rectangle
    private static LinearGradient CreateStripe(double top, GradientSpread spread) => new(new(400, top), new(520, top), Colors.MediumSlateBlue, Colors.Orange) { Spread = spread };

    private static LinearGradient CreateMix(ColorInterpolation interpolation) => new(new(160, 0), new(768, 0), Colors.Blue, Colors.Yellow) { Interpolation = interpolation };
}
