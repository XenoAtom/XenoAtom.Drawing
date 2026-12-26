using XenoAtom.Drawing;
using XenoAtom.Drawing.Text;

namespace Gallery.Pages;

/// <summary>A website in the window of a browser: photos with rounded corners, texts over them, cards with shadows, and a bar of glass.</summary>
internal sealed class WebsitePage : Page
{
    private static readonly Color s_ink = Color.Parse("#17302c");
    private static readonly Color s_muted = Color.Parse("#64756f");
    private static readonly Color s_accent = Color.Parse("#e4572e");

    private static readonly GeometryPath s_star = GeometryPath.Parse("M12 2l3 6.6 7.2.8-5.4 4.8 1.6 7.1L12 17.6l-6.4 3.7 1.6-7.1L1.8 9.4 9 8.6z");
    private static readonly GeometryPath s_heart = GeometryPath.Parse("M12 21C5 15.5 2 12 2 8.2A5.2 5.2 0 0 1 12 6A5.2 5.2 0 0 1 22 8.2C22 12 19 15.5 12 21Z");

    private readonly PictureRecorder _recorder = new();
    private readonly TextPen _pen;
    private readonly Picture _picture;

    public WebsitePage()
    {
        _pen = new TextPen(_recorder);
        DrawHero(new RectF64(0, 58, Width, 316));
        DrawPlaces();
        DrawSearch(new RectF64(96, 288, 704, 344));
        DrawBrowser();
        _picture = _recorder.Finish();
        _pen.Dispose();
    }

    public override Color Background => Colors.White;

    public override void Draw(PictureRecorder recorder, double seconds) => recorder.Draw(_picture);

    private void DrawBrowser()
    {
        // The tabs. The one in front has round corners at its foot too
        _recorder.FillRect(new RectF64(0, 0, Width, 30), Color.Parse("#d5dce6"));
        string[] colors = ["#ff5f57", "#febc2e", "#28c840"];
        for (var i = 0; i < colors.Length; i++)
        {
            _recorder.FillEllipse(GetCircle(new(18 + i * 16, 15), 5), Color.Parse(colors[i]));
        }
        _recorder.Fill(GeometryPath.Parse("M72 30A6 6 0 0 0 78 24V13A7 7 0 0 1 85 6H243A7 7 0 0 1 250 13V24A6 6 0 0 0 256 30Z"), Colors.White);
        _recorder.FillRoundedRect(new RoundedRectF64(new RectF64(88, 11, 101, 24), 4), s_accent);
        _recorder.Fill(GeometryPath.Parse("M94.5 13 99 21.5H90z"), Colors.White);
        _pen.Write("Pine & Tide – cabins", Fonts.GetSans(10.5), s_ink, 107, 10);
        _pen.Write("×", Fonts.GetSans(13), s_muted, 236, 8.5);
        _recorder.FillRoundedRect(new RoundedRectF64(new RectF64(270, 11, 283, 24), 4), Palette.Sky);
        _pen.Write("Tides this week", Fonts.GetSans(10.5), s_muted, 289, 10);
        _pen.Write("+", Fonts.GetSans(15), s_muted, 396, 5);

        // The address
        _recorder.FillRect(new RectF64(0, 30, Width, 58), Colors.White);
        var arrow = new Stroke(1.7) { Cap = LineCap.Round, Join = LineJoin.Round };
        _recorder.Stroke(GeometryPath.Parse("M24 44H12M17 39 12 44 17 49"), arrow, s_ink);
        _recorder.Stroke(GeometryPath.Parse("M38 44H50M45 39 50 44 45 49"), arrow, Color.Parse("#b7c2bf"));
        _recorder.Stroke(GeometryPath.Parse("M75.5 41A5.5 5.5 0 1 0 76 45.5M76 38V41.5H72.5"), arrow, s_ink);
        _recorder.FillRoundedRect(new RoundedRectF64(new RectF64(92, 34, 700, 54), 10), Color.Parse("#eff2f5"));
        _recorder.FillRoundedRect(new RoundedRectF64(new RectF64(102, 43, 110, 49), 1.5), s_muted);
        _recorder.Stroke(GeometryPath.Parse("M103.5 43V41A2.5 2.5 0 0 1 108.5 41V43"), new Stroke(1.3), s_muted);
        var address = _pen.Write("pine-and-tide.example", Fonts.GetSans(11), s_ink, 117, 36.5);
        _pen.Write("/cabins", Fonts.GetSans(11), s_muted, 117 + address.Width, 36.5);
        _recorder.Fill(s_star, Palette.Amber, Matrix3x2F64.CreateScale(0.55) * Matrix3x2F64.CreateTranslation(680, 37.5));
        _recorder.FillEllipse(GetCircle(new(724, 44), 9), new LinearGradient(new(715, 35), new(733, 53), Palette.Teal, Palette.Indigo));
        _pen.Write("M", Fonts.GetSans(10.5, 700), Colors.White, 724, 37, 0.5);
        for (var i = 0; i < 3; i++)
        {
            _recorder.FillEllipse(GetCircle(new(752, 39 + i * 5), 1.5), s_ink);
        }
        _recorder.FillRect(new RectF64(0, 57.5, Width, 58), Color.Parse("#d5dce6"));

        // How far one has scrolled
        _recorder.FillRoundedRect(new RoundedRectF64(new RectF64(791, 62, 797, 190), 3), Colors.Black.WithAlpha(0.35));
    }

    private void DrawHero(RectF64 bounds)
    {
        using (_recorder.Clip(bounds))
        {
            // The hero of the page is larger than the image, so the picture is drawn again
            _recorder.Draw(SampleImages.ForestPicture, Matrix3x2F64.CreateScale(Width / 720) * Matrix3x2F64.CreateTranslation(0, 6));
            _recorder.FillRect(bounds, new LinearGradient(new(0, 0), new(560, 0), Color.Parse("#0b3f3a").WithAlpha(0.88), Color.Parse("#0b3f3a").WithAlpha(0)));
            _recorder.FillRect(bounds, new LinearGradient(new(0, 58), new(0, 150), Color.Parse("#0b3f3a").WithAlpha(0.6), Color.Parse("#0b3f3a").WithAlpha(0)));
        }

        // The bar with the links is a pane of glass
        var bar = new RoundedRectF64(new RectF64(24, 70, 776, 104), 17);
        _recorder.DrawBackdrop(bar, new Backdrop { Blur = 18 });
        _recorder.FillRoundedRect(bar, Color.Parse("#0b3f3a").WithAlpha(0.6));
        _recorder.StrokeRoundedRect(bar.Deflate(0.5), new Stroke(1), Colors.White.WithAlpha(0.25));
        _recorder.Fill(GeometryPath.Parse("M48 77 57 94H39zM56 83 62 94H57.5L53.5 86.5z"), Colors.White);
        _pen.Write("Pine & Tide", Fonts.GetDisplay(15, 650), Colors.White, 70, 77.5);
        string[] links = ["Cabins", "Map", "Stories", "Gift cards"];
        double x = 420;
        for (var i = 0; i < links.Length; i++)
        {
            x += 22 + _pen.Write(links[i], Fonts.GetSans(11.5, i == 0 ? 650 : 450), Colors.White, x, 79).Width;
        }
        _recorder.FillRoundedRect(new RoundedRectF64(new RectF64(694, 75, 771, 99), 12), Colors.White);
        _pen.Write("Sign in", Fonts.GetSans(11.5, 650), s_ink, 732.5, 79, 0.5);

        var title = new Font(Fonts.Serif, 47, new FontOptions { Variations = [new FontVariation("wght", 600), new FontVariation("opsz", 144)] });
        _pen.Write("Wake up where", title, Colors.White, 48, 118);
        _pen.Write("the birds do", title, Colors.White, 48, 166);
        _pen.Write("142 small cabins in quiet woods, each one a short walk", Fonts.GetSans(13), Colors.White.WithAlpha(0.88), 50, 229);
        _pen.Write("from the sea.", Fonts.GetSans(13), Colors.White.WithAlpha(0.88), 50, 247);
    }

    private void DrawSearch(RectF64 bounds)
    {
        var card = new RoundedRectF64(bounds, 16);
        _recorder.DrawShadow(card, new Shadow { Color = s_ink.WithAlpha(0.3), Offset = new SizeF64(0, 12), Blur = 34 });
        _recorder.DrawShadow(card, new Shadow { Color = s_ink.WithAlpha(0.15), Offset = new SizeF64(0, 1), Blur = 4 });
        _recorder.FillRoundedRect(card, Colors.White);
        (string Name, string Value)[] fields = [("Where", "Anywhere by the sea"), ("Arrive", "Fri, 12 June"), ("Leave", "Mon, 15 June"), ("Guests", "2 and a dog")];
        ReadOnlySpan<double> lefts = [120, 282, 382, 490];
        for (var i = 0; i < fields.Length; i++)
        {
            _pen.Write(fields[i].Name, Fonts.GetSans(9.5, 700), s_ink, lefts[i], bounds.Top + 11);
            _pen.Write(fields[i].Value, Fonts.GetSans(12), s_muted, lefts[i], bounds.Top + 26);
            if (i > 0)
            {
                _recorder.FillRect(RectF64.FromSize(lefts[i] - 16, bounds.Top + 14, 1, 28), Color.Parse("#e2e8e6"));
            }
        }
        var button = new RoundedRectF64(new RectF64(600, bounds.Top + 9, 694, bounds.Bottom - 9), 11);
        _recorder.FillRoundedRect(button, new LinearGradient(button.Rect.TopLeft, button.Rect.BottomLeft, Color.Parse("#f2703f"), Color.Parse("#dc4a24")));
        _pen.Write("Search", Fonts.GetSans(13, 650), Colors.White, 647, bounds.Top + 19, 0.5);
    }

    private void DrawPlaces()
    {
        _recorder.FillRect(new RectF64(0, 316, Width, Height), Color.Parse("#f6f8f5"));
        _pen.Write("Guests loved these", new Font(Fonts.Serif, 19, new FontOptions { Variations = [new FontVariation("wght", 650), new FontVariation("opsz", 40)] }), s_ink, 48, 353);
        _pen.Write("See all 142", Fonts.GetSans(11.5, 600), s_accent, 740, 359, 1);

        (string Name, string Place, string Price, string Rating, Bitmap Photo)[] places =
        [
            ("Lantern Hut", "Foxglove Bay", "€ 96", "4.9", SampleImages.Landscape), ("The Pinecone", "Upper Moss", "€ 84", "4.8", SampleImages.Forest),
            ("Sandpiper", "Long Beach", "€ 112", "4.9", SampleImages.Beach), ("Hill House", "Windy Gap", "€ 78", "4.7", SampleImages.Balloons),
        ];
        for (var i = 0; i < places.Length; i++)
        {
            var bounds = RectF64.FromSize(48 + i * 176, 386, 164, 170);
            var card = new RoundedRectF64(bounds, 12);
            _recorder.DrawShadow(card, new Shadow { Color = s_ink.WithAlpha(0.13), Offset = new SizeF64(0, 3), Blur = 12 });
            _recorder.FillRoundedRect(card, Colors.White);
            var photo = new RoundedRectF64(RectF64.FromSize(bounds.Left, bounds.Top, bounds.Width, 74), topLeft: 12, topRight: 12, bottomRight: 0, bottomLeft: 0);
            using (_recorder.Clip(photo))
            {
                _recorder.DrawImage(places[i].Photo, RectF64.FromSize(bounds.Left, bounds.Top - 14, bounds.Width, bounds.Width / 1.5));
            }

            var button = new RoundedRectF64(GetCircle(new(bounds.Right - 17, bounds.Top + 17), 10), 10);
            _recorder.DrawBackdrop(button, new Backdrop { Blur = 8 });
            _recorder.FillRoundedRect(button, Colors.White.WithAlpha(0.7));
            _recorder.Fill(s_heart, i == 2 ? s_accent : s_ink, Matrix3x2F64.CreateScale(0.48) * Matrix3x2F64.CreateTranslation(bounds.Right - 22.8, bounds.Top + 11.2));

            _pen.Write(places[i].Name, Fonts.GetSans(12, 650), s_ink, bounds.Left + 11, bounds.Top + 79);
            _pen.Write(places[i].Rating, Fonts.GetSans(11, 600), s_ink, bounds.Right - 11, bounds.Top + 80, 1);
            _recorder.Fill(s_star, Palette.Amber, Matrix3x2F64.CreateScale(0.44) * Matrix3x2F64.CreateTranslation(bounds.Right - 39, bounds.Top + 82.5));
            var price = _pen.Write(places[i].Price, Fonts.GetSans(11, 700), s_ink, bounds.Left + 11, bounds.Top + 96);
            _pen.Write($"a night · {places[i].Place}", Fonts.GetSans(10), s_muted, bounds.Left + 15 + price.Width, bounds.Top + 97);
        }
    }
}
