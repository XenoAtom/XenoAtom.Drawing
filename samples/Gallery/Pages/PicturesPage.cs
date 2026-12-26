using XenoAtom.Drawing;

namespace Gallery.Pages;

/// <summary>A picture is recorded once. Then it is drawn as often as one likes, also in other pictures.</summary>
internal sealed class PicturesPage : Page
{
    private static readonly RectF64[] s_cards = [new(32, 84, 264, 470), new(284, 84, 516, 470), new(536, 84, 768, 470)];

    private readonly Picture _captions = Captions.Create("Pictures", "`Finish` gives a `Picture`, which `Draw` draws again and again, also into other pictures",
        ("one fish, drawn 120 times", 148, 446), ("each branch has the smaller tree twice", 400, 446), ("one piece, turned and mirrored", 652, 446));

    private readonly LinearGradient _sea = new(new(0, 84), new(0, 432), Color.Parse("#3fc3d8"), Color.Parse("#123a86"));
    private readonly RadialGradient _evening = new(new(400, 432), 330, [new(0, Color.Parse("#ffe0c2")), new(0.5, Color.Parse("#ffc3c0")), new(1, Color.Parse("#b7a6e8"))]);
    private readonly Picture _fish = CreateFish();
    private readonly Picture _tree = CreateTree(levels: 10);
    private readonly Picture _piece = CreatePiece();

    public override void Draw(PictureRecorder recorder, double seconds)
    {
        foreach (var card in s_cards)
        {
            DrawCard(recorder, card);
        }
        recorder.Draw(_captions);

        // A shoal: each fish is a bit farther from the middle, and swims around it
        using (recorder.Clip(GetView(0)))
        {
            recorder.FillRect(s_cards[0], _sea);
            for (var i = 0; i < 120; i++)
            {
                var angle = i * 2.39996;
                var radius = 13.5 * Math.Sqrt(i + 4);
                var place = Matrix3x2F64.CreateScale(0.42 + i * 0.0045)
                    * Matrix3x2F64.CreateRotation(angle + Math.PI / 2 + 0.2 * Math.Sin(i * 1.7))
                    * Matrix3x2F64.CreateTranslation(148 + radius * Math.Cos(angle), 260 + radius * Math.Sin(angle));
                recorder.Draw(_fish, place);
            }
        }

        using (recorder.Clip(GetView(1)))
        {
            recorder.FillRect(s_cards[1], _evening);
            recorder.FillEllipse(GetCircle(new(400, 262), 88), Color.Parse("#fff1d6").WithAlpha(0.75));
            recorder.FillEllipse(new RectF64(250, 408, 550, 500), Color.Parse("#7a5a9c"));
            recorder.Draw(_tree, Matrix3x2F64.CreateScale(0.85) * Matrix3x2F64.CreateTranslation(403, 416));
        }

        using (recorder.Clip(GetView(2)))
        {
            recorder.FillRect(s_cards[2], Palette.Night);
            for (var i = 0; i < 12; i++)
            {
                // Every second one is mirrored, so that its edges fit to the ones beside it
                var place = Matrix3x2F64.CreateScale(1, i % 2 == 0 ? 1 : -1) * Matrix3x2F64.CreateRotation((i + i % 2) * Math.Tau / 12) * Matrix3x2F64.CreateTranslation(652, 260);
                recorder.Draw(_piece, place);
            }
        }
    }

    // The upper part of a card, above its caption
    private static RoundedRectF64 GetView(int index)
    {
        var card = s_cards[index];
        return new RoundedRectF64(new RectF64(card.Left + 8, card.Top + 8, card.Right - 8, card.Bottom - 34), 8);
    }

    private static Picture CreateFish()
    {
        var recorder = new PictureRecorder();
        recorder.Fill(GeometryPath.Parse("M-14 0C-22-4-28-12-30-13C-27-5-27 5-30 13C-28 12-22 4-14 0Z"), Color.Parse("#ff8a3d"));
        recorder.Fill(GeometryPath.Parse("M24 0C14-13-6-13-18 0C-6 13 14 13 24 0Z"), new LinearGradient(new(0, -10), new(0, 10), Color.Parse("#ffc145"), Color.Parse("#ff6b5e")));
        recorder.Fill(GeometryPath.Parse("M4-9.6C-1-3-1 3 4 9.6L-2 9.8C-7 3-7-3-2-9.8Z"), Color.Parse("#fff7ea"));
        recorder.FillEllipse(RectF64.FromSize(12, -5, 5, 5), Colors.White);
        recorder.FillEllipse(RectF64.FromSize(13.5, -4, 3, 3), Palette.Ink);
        return recorder.Finish();
    }

    private static Picture CreateTree(int levels)
    {
        var recorder = new PictureRecorder();
        recorder.FillEllipse(RectF64.FromSize(-22, -20, 40, 34), Color.Parse("#ff7fa8").WithAlpha(0.8));
        recorder.FillEllipse(RectF64.FromSize(-8, -26, 26, 24), Color.Parse("#ffd0dc"));
        var tree = recorder.Finish();

        var branch = GeometryPath.Parse("M-6 0C-4-24-5-50-4-78H4C5-50 4-24 6 0Z");
        for (var i = 0; i < levels; i++)
        {
            recorder.Clear();
            recorder.Fill(branch, Color.Lerp(Color.Parse("#8f5a75"), Color.Parse("#4a2b52"), (double)i / levels));
            recorder.Draw(tree, Matrix3x2F64.CreateScale(0.74) * Matrix3x2F64.CreateRotation(-0.28) * Matrix3x2F64.CreateTranslation(0, -70));
            recorder.Draw(tree, Matrix3x2F64.CreateScale(0.7) * Matrix3x2F64.CreateRotation(0.33) * Matrix3x2F64.CreateTranslation(0, -76));
            tree = recorder.Finish();
        }
        return tree;
    }

    // A twelfth of a circle, from the angle 0 to 30 degrees
    private static Picture CreatePiece()
    {
        var recorder = new PictureRecorder();
        var wedge = new PathBuilder().AddPolygon(PointF64.Zero, new(240, 0), new(240 * Math.Cos(Math.Tau / 12), 120)).Build();
        using (recorder.Clip(wedge))
        {
            for (var i = 0; i < 9; i++)
            {
                var color = Color.FromOklch(0.72, 0.16, 200 + i * 24);
                recorder.Fill(GeometryPath.Parse("M0 0C8-9 22-9 32 0C22 9 8 9 0 0Z"), color, Matrix3x2F64.CreateScale(0.7 + i * 0.12) * Matrix3x2F64.CreateRotation(0.25 + (i % 3 - 1) * 0.5) * Matrix3x2F64.CreateTranslation(6 + i * 17, i % 2 * i * 3.2));
                recorder.StrokeEllipse(GetCircle(new(18 + i * 19, i % 3 * i * 2.2), 5 + i * 1.6), new Stroke(1.2), Color.FromOklch(0.85, 0.12, 60 + i * 22));
                recorder.FillEllipse(GetCircle(new(26 + i * 18, 3 + i * 4.2), 1.5 + i * 0.35), Color.FromOklch(0.9, 0.1, 90 + i * 30));
            }
            recorder.StrokeEllipse(GetCircle(PointF64.Zero, 102), new Stroke(1.5), Palette.Amber);
            recorder.StrokeEllipse(GetCircle(PointF64.Zero, 62), new Stroke(1), Palette.Sky);
        }
        return recorder.Finish();
    }
}
