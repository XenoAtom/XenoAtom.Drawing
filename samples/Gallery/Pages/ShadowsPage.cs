using XenoAtom.Drawing;

namespace Gallery.Pages;

/// <summary>The shadows of rectangles, as box-shadow of CSS has them.</summary>
internal sealed class ShadowsPage : Page
{
    private static readonly Shadow[] s_shadows =
    [
        new() { Color = Colors.Black.WithAlpha(0.35f), Offset = new SizeF64(0, 2), Blur = 4 },
        new() { Color = Colors.Black.WithAlpha(0.35f), Offset = new SizeF64(0, 8), Blur = 24 },
        new() { Color = Colors.Black.WithAlpha(0.45f), Offset = new SizeF64(10, 10) },
        new() { Color = Colors.MediumSlateBlue.WithAlpha(0.45f), Spread = 8 },
    ];

    private readonly LinearGradient _button = new(new(0, 292), new(0, 344), Colors.MediumSlateBlue, Colors.SlateBlue);
    private readonly Picture _captions = Captions.Create("Shadows",
        ("Offset 2, Blur 4", 115, 214), ("Offset 8, Blur 24", 305, 214), ("Offset 10, no Blur", 495, 214), ("Spread 8, no Blur", 685, 214),
        ("Its own color", 135, 400), ("IsInner", 320, 400), ("One from below, one from above", 498, 400), ("Two, as a real light", 686, 400));

    public override Color Background { get; } = Color.Parse("#e9ecf5");

    public override void Draw(PictureRecorder recorder, double seconds)
    {
        recorder.Draw(_captions);

        for (var i = 0; i < s_shadows.Length; i++)
        {
            var card = new RoundedRectF64(RectF64.FromSize(50 + i * 190, 84, 130, 104), 14);
            recorder.DrawShadow(card, s_shadows[i]);
            recorder.FillRoundedRect(card, Colors.White);
        }

        // A button that shines on what is below it
        var button = new RoundedRectF64(new RectF64(60, 292, 210, 344), 26);
        recorder.DrawShadow(button, new Shadow { Color = Colors.MediumSlateBlue.WithAlpha(0.7f), Offset = new SizeF64(0, 10), Blur = 26, Spread = -4 });
        recorder.FillRoundedRect(button, _button);

        // A field that is pressed in: the shadow comes after the shape
        var field = new RoundedRectF64(new RectF64(250, 292, 390, 344), 12);
        recorder.FillRoundedRect(field, Colors.White);
        recorder.DrawShadow(field, new Shadow { Color = Colors.Black.WithAlpha(0.35f), Offset = new SizeF64(0, 3), Blur = 8, IsInner = true });

        // The same material as the ground
        var soft = new RoundedRectF64(new RectF64(446, 266, 550, 370), 26);
        recorder.DrawShadow(soft, new Shadow { Color = Color.Parse("#a9b1cc"), Offset = new SizeF64(9, 9), Blur = 20 });
        recorder.DrawShadow(soft, new Shadow { Color = Colors.White, Offset = new SizeF64(-9, -9), Blur = 20 });
        recorder.FillRoundedRect(soft, Color.Parse("#e9ecf5"));

        var sheet = new RoundedRectF64(new RectF64(622, 266, 750, 370), 14);
        recorder.DrawShadow(sheet, new Shadow { Color = Colors.Black.WithAlpha(0.16f), Offset = new SizeF64(0, 18), Blur = 36 });
        recorder.DrawShadow(sheet, new Shadow { Color = Colors.Black.WithAlpha(0.22f), Offset = new SizeF64(0, 2), Blur = 5 });
        recorder.FillRoundedRect(sheet, Colors.White);
    }
}
