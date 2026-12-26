using XenoAtom.Drawing;
using XenoAtom.Drawing.Text;

namespace Gallery.Pages;

/// <summary>The shadows of rectangles, as box-shadow of CSS has them, on the things of an interface that need one.</summary>
internal sealed class ShadowsPage : Page
{
    private static readonly Color s_ground = Color.Parse("#e6eaf5");
    private static readonly Color s_shade = Color.Parse("#26316b");

    private readonly LinearGradient _button = new(new(48, 0), new(180, 0), Palette.Indigo, Palette.Pink);
    private readonly LinearGradient _track = new(new(247, 0), new(330, 0), Palette.Teal, Palette.Sky);
    private readonly GeometryPath _dial = new PathBuilder().ArcAround(new(496, 370), 45, 0.75 * Math.PI, 1.05 * Math.PI).Build();
    private readonly ImagePattern _photo = new(SampleImages.Landscape) { Transform = Matrix3x2F64.CreateScale(136 / 720.0) * Matrix3x2F64.CreateTranslation(618, 295) };
    private readonly Picture _texts = CreateTexts();
    private readonly Picture _captions = Captions.Create("Shadows", "`DrawShadow` has the shadows of CSS: soft, sharp, colored, inside, and as many as a shape needs",
        ("`Offset 2, Blur 6`", 114, 246), ("`Offset 14, Blur 36`", 304, 246), ("`Offset 6`, no blur", 496, 246), ("`Spread 4`, no blur", 686, 246),
        ("a `Color` of its own", 114, 450), ("`IsInner`", 304, 450), ("one dark, one bright", 496, 450), ("three for one card", 686, 450));

    public override Color Background => s_ground;

    public override void Draw(PictureRecorder recorder, double seconds)
    {
        recorder.Draw(_captions);

        // A row of a list lies nearly on the ground
        for (var i = 0; i < 3; i++)
        {
            var row = new RoundedRectF64(RectF64.FromSize(42, 102 + i * 44, 144, 36), 9);
            recorder.DrawShadow(row, new Shadow { Color = s_shade.WithAlpha(0.28), Offset = new SizeF64(0, 2), Blur = 6 });
            recorder.FillRoundedRect(row, Colors.White);
            recorder.FillEllipse(RectF64.FromSize(50, 110 + i * 44, 20, 20), Color.FromOklch(0.75, 0.14, 40 + i * 100));
        }

        // A menu is far above it
        var menu = new RoundedRectF64(new RectF64(236, 98, 372, 232), 12);
        recorder.DrawShadow(menu, new Shadow { Color = s_shade.WithAlpha(0.42), Offset = new SizeF64(0, 14), Blur = 36 });
        recorder.FillRoundedRect(menu, Colors.White);
        recorder.FillRoundedRect(new RoundedRectF64(new RectF64(242, 134, 366, 160), 7), Palette.Indigo);

        // Paper that somebody has cut out
        var label = new RoundedRectF64(new RectF64(432, 124, 554, 200), 10);
        recorder.DrawShadow(label, new Shadow { Color = Palette.Ink, Offset = new SizeF64(6, 6) });
        recorder.FillRoundedRect(label, Palette.Amber);
        recorder.StrokeRoundedRect(label, new Stroke(2.5), Palette.Ink);

        // The field that has the focus. Its shadow is a ring
        var field = new RoundedRectF64(new RectF64(618, 144, 754, 182), 9);
        recorder.DrawShadow(field, new Shadow { Color = Palette.Indigo.WithAlpha(0.35), Spread = 4 });
        recorder.FillRoundedRect(field, Colors.White);
        recorder.StrokeRoundedRect(field.Deflate(0.75), new Stroke(1.5), Palette.Indigo);
        recorder.FillRect(new RectF64(686, 154, 687.5, 172), Palette.Indigo);

        // A button that shines on what is below it
        var button = new RoundedRectF64(new RectF64(42, 344, 186, 392), 24);
        recorder.DrawShadow(button, new Shadow { Color = Palette.Pink.WithAlpha(0.75), Offset = new SizeF64(0, 12), Blur = 28, Spread = -6 });
        recorder.FillRoundedRect(button, _button);

        // Things that are pressed in: the shadow comes after the shape
        for (var i = 0; i < 3; i++)
        {
            var groove = new RoundedRectF64(RectF64.FromSize(240, 322 + i * 36, 128, 20), 10);
            recorder.FillRoundedRect(groove, Color.Parse("#d3d9ea"));
            recorder.FillRoundedRect(new RoundedRectF64(RectF64.FromSize(240, 322 + i * 36, 100 - i * 26, 20), 10), _track);
            recorder.DrawShadow(groove, new Shadow { Color = s_shade.WithAlpha(0.6), Offset = new SizeF64(0, 3), Blur = 7, IsInner = true });
        }

        // A knob of the same material as the ground: the light comes from the upper left
        var knob = new RoundedRectF64(RectF64.FromSize(496 - 34, 370 - 34, 68, 68), 34);
        recorder.DrawShadow(knob, new Shadow { Color = Color.Parse("#98a4c8"), Offset = new SizeF64(9, 9), Blur = 20 });
        recorder.DrawShadow(knob, new Shadow { Color = Colors.White, Offset = new SizeF64(-9, -9), Blur = 20 });
        recorder.Stroke(_dial, new Stroke(5) { Cap = LineCap.Round }, Palette.Teal);
        recorder.FillRoundedRect(knob, s_ground);
        recorder.StrokeLine(new(503, 349), new(508, 341), new Stroke(4) { Cap = LineCap.Round }, Palette.Teal);

        // A near shadow and two wide ones look like a real light
        var card = new RoundedRectF64(new RectF64(618, 298, 754, 430), 14);
        recorder.DrawShadow(card, new Shadow { Color = s_shade.WithAlpha(0.2), Offset = new SizeF64(0, 26), Blur = 48 });
        recorder.DrawShadow(card, new Shadow { Color = s_shade.WithAlpha(0.18), Offset = new SizeF64(0, 8), Blur = 16 });
        recorder.DrawShadow(card, new Shadow { Color = s_shade.WithAlpha(0.25), Offset = new SizeF64(0, 1), Blur = 3 });
        recorder.FillRoundedRect(card, Colors.White);
        recorder.FillRoundedRect(new RoundedRectF64(new RectF64(618, 298, 754, 384), topLeft: 14, topRight: 14, bottomRight: 0, bottomLeft: 0), _photo);

        recorder.Draw(_texts);
    }

    private static Picture CreateTexts()
    {
        var recorder = new PictureRecorder();
        using var builder = new TextLayoutBuilder(Fonts.Fallback);
        var normal = new TextStyle(Fonts.GetSans(11.5, 500), Palette.Ink);
        Write("Coffee at nine", normal, 78, 112);
        Write("Call the printer", normal, 78, 156);
        Write("Water the plants", normal, 78, 200);
        Write("Open", normal, 254, 108);
        Write("Rename", normal with { Color = Colors.White }, 254, 139);
        Write("Make a copy", normal, 254, 170);
        Write("Delete", normal with { Color = Palette.Coral }, 254, 201);
        Write("SALE", new TextStyle(Fonts.GetDisplay(34, 800), Palette.Ink) { LetterSpacing = 2 }, 446, 140);
        Write("ada@host", normal, 630, 154);
        Write("Start now", new TextStyle(Fonts.GetDisplay(17, 600), Colors.White), 76, 357);
        Write("Evening hills", new TextStyle(Fonts.GetDisplay(13.5, 600), Palette.Ink), 630, 390);
        Write("720 × 480 pixels", new TextStyle(Fonts.GetSans(9.5), Palette.Muted), 630, 408);
        return recorder.Finish();

        void Write(string text, TextStyle style, double left, double top) => builder.Clear().Append(text, style).Build().Draw(recorder, new PointF64(left, top));
    }
}
