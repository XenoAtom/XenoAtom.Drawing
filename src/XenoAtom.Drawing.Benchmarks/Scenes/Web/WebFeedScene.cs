using System.Globalization;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Text;

namespace XenoAtom.Drawing.Benchmarks.Scenes.Web;

/// <summary>
/// A list of what people wrote: 30 posts in seven scripts, with emoji, round images of the writers, and one to four photos in clips in clips. A bar like frosted glass is over
/// all of it. While it moves, a film with eight images plays, a heart jumps, somebody is typing, and a message comes and goes.
/// </summary>
internal sealed class WebFeedScene : WebScene, IScrollingPage
{
    private const double ColumnLeft = 448;
    private const double ColumnWidth = 600;
    private const double Start = 40;
    private const int PostCount = 30;
    private const int FilmPost = 1;
    private const int FilmLength = 8;

    private static readonly SceneColor s_page = new ColorRgba8(238, 240, 244);
    private static readonly SceneColor s_white = new ColorRgba8(255, 255, 255);
    private static readonly SceneColor s_line = new ColorRgba8(222, 226, 232);
    private static readonly SceneColor s_soft = new ColorRgba8(236, 239, 244);
    private static readonly SceneColor s_accent = new ColorRgba8(28, 110, 230);
    private static readonly SceneColor s_heart = new ColorRgba8(226, 36, 78);
    private static readonly SceneColor s_icon = new ColorRgba8(98, 106, 120);
    private static readonly SceneColor s_glass = new ColorRgba8(255, 255, 255, 170);
    private static readonly SceneColor s_dark = new ColorRgba8(30, 34, 44);
    private static readonly SceneColor s_shadow = new ColorRgba8(16, 24, 40, 60);
    private static readonly SceneColor s_hairline = new ColorRgba8(0, 0, 0, 28);

    private static readonly WebStyle s_brand = new(24, new(28, 110, 230)) { Family = WebFamily.Condensed, Weight = 900 };
    private static readonly WebStyle s_menu = new(17, new(36, 42, 54)) { Weight = 500 };
    private static readonly WebStyle s_text = new(16, new(30, 34, 44)) { LineHeight = 1.45, LinkColor = new(28, 110, 230) };
    private static readonly WebStyle s_name = new(15, new(24, 28, 38)) { Weight = 700 };
    private static readonly WebStyle s_small = new(13, new(98, 106, 120));
    private static readonly WebStyle s_heading = new(17, new(24, 28, 38)) { Weight = 700 };
    private static readonly WebStyle s_light = new(14, new(255, 255, 255)) { Weight = 600 };

    private static readonly string[] s_texts =
    [
        "Moved the desk to the window today. *Best decision of the year* 😀 and it cost nothing.",
        "This is how the ball goes when nobody holds it. Watch until the end! 👍🏻",
        "مرحبا بالعالم السلام عليكم ورحمة الله وبركاته كيف حالك اليوم",
        "Three photos from the walk along the river. The light was gone after five minutes, so there is no fourth one. [#river] [#evening]",
        "Is there anybody who still prints their maps? Asking for a friend who is *lost in the hills* and has a printer 👨‍👩‍👧",
        "שלום עולם",
        "The new bridge opens on Monday. I walked over it with the people who built it, and they were prouder than anybody in the news. Read the long version at [the-even-edge.example/bridge]",
        "नमस्ते विद्या शक्ति प्रकाश",
        "日本語の文字 東京 日本 国人 大文字 漢字 本文",
        "ที่นี่ น้ำ เกม",
        "Small question: `git blame` says that I wrote this, but I have never been *that* clever ❤️",
        "Four pictures of the same tree in one year. Guess which one is my favorite [#trees]",
    ];

    // The ring around the image of somebody who has a new story.
    private static readonly SweepGradient s_ring = new(new(36, 36), [new(0, new ColorRgba8(255, 180, 40)), new(0.35, new ColorRgba8(240, 50, 90)), new(0.7, new ColorRgba8(150, 60, 220)), new(1, new ColorRgba8(255, 180, 40))]) { Interpolation = ColorInterpolation.EncodedSrgb };

    private readonly (object Picture, double Top, double Height)[] _posts = new (object, double, double)[PostCount];
    private readonly Bitmap[] _film = new Bitmap[FilmLength];
    private object _bar = null!;
    private object _menu = null!;
    private object _side = null!;
    private object _stories = null!;
    private object _message = null!;
    private GeometryPath _heart = null!;
    private RectF64 _filmPlace;

    public override string Name => "Web feed";

    protected override void Load(WebPainter painter)
    {
        var icons = SceneIcons.Create(24);
        _heart = icons[2];
        _bar = painter.Record(() => DrawBar(painter, icons));
        _menu = painter.Record(() => DrawMenu(painter, icons));
        _side = painter.Record(() => DrawSide(painter));
        _stories = painter.Record(() => DrawStories(painter));
        _message = painter.Record(() =>
        {
            painter.Canvas.DrawShadow(new(0, 6, 320, 62), 28, 12, s_shadow, Matrix3x2F64.Identity);
            painter.FillBox(new(0, 0, 320, 56), 28, s_dark);
            painter.DrawImage(SceneImages.CreateAvatar(9, 96), RectF64.FromSize(8, 8, 40, 40), 20);
            painter.DrawText(60, 18, "Lena has answered you 👍", s_light);
        });
        for (var i = 0; i < _film.Length; i++)
        {
            _film[i] = SceneImages.CreateFilm(7, i, _film.Length, 480, 270);
        }
        var top = 224.0;
        for (var i = 0; i < _posts.Length; i++)
        {
            var height = 0.0;
            _posts[i] = (painter.Record(() => height = DrawPost(painter, icons, i)), top, height);
            top += height + 14;
        }
    }

    public override void Draw(SceneCanvas canvas, SceneFrame frame)
    {
        DrawContent(canvas, frame);
        DrawFixed(canvas, frame);
    }

    public void DrawContent(SceneCanvas canvas, SceneFrame frame)
    {
        var scroll = Start + frame.Scroll / Scale;
        canvas.FillRect(new(0, 0, Width, Height), s_page, Matrix3x2F64.Identity);
        canvas.Draw(_stories, At(ColumnLeft, 72 - scroll));
        foreach (var (picture, top, _) in _posts)
        {
            canvas.Draw(picture, At(ColumnLeft, top - scroll));
        }

        // The film is in the tree because it changes, one image after the other. Plan 16 gives a place in a picture whose image can change.
        var film = At(ColumnLeft, _posts[FilmPost].Top - scroll);
        canvas.BeginClip(_filmPlace, 12, film);
        canvas.DrawImage(_film[frame.Index / 4 % _film.Length], _filmPlace, film);
        canvas.EndClip();

        // Somebody likes the first post: the heart grows, and goes back to its size.
        var jump = 1 + 0.6 * Math.Sin(Math.PI * Math.Min(1, GetProgress(frame.Index, 60) * 3));
        canvas.Fill(_heart, s_heart, Around(new(ColumnLeft + 29, _posts[0].Top + _posts[0].Height - 23 - scroll), jump * 18 / 24, 0, 24, 24));
    }

    public void DrawFixed(SceneCanvas canvas, SceneFrame frame)
    {
        canvas.Draw(_menu, At(168, 80));
        canvas.Draw(_side, At(1072, 80));

        // The bar. In CSS it is a blur of 20 pixels and more color, of numbers of sRGB. Plan 13 gives filters this color space.
        canvas.DrawBackdrop(new(0, 0, Width, 56 * Scale), 0, 20 * Scale, 1.8);
        canvas.FillRect(new(0, 0, ViewWidth, 56), s_glass, At(0, 0));
        canvas.Draw(_bar, At(0, 0));

        // Three dots while somebody is typing
        for (var i = 0; i < 3; i++)
        {
            canvas.FillEllipse(new(0, 0, 7, 7), s_icon, At(1139 + i * 12, 706 - 5 * Math.Max(0, Math.Sin(frame.Index * 0.25 - i * 0.8))));
        }

        // The message comes from below and goes again.
        var shown = Math.Clamp(1.5 - Math.Abs(GetProgress(frame.Index, 120) * 4 - 2), 0, 1);
        if (shown > 0)
        {
            var place = At((ViewWidth - 320) / 2, ViewHeight - 90 * Ease(shown));
            var isFading = BeginFade(canvas, new(-40, -40, 360, 110), shown, place);
            canvas.Draw(_message, place);
            EndFade(canvas, isFading);
        }
    }

    private static void DrawBar(WebPainter painter, GeometryPath[] icons)
    {
        painter.FillBox(new(0, 55.5, ViewWidth, 56), 0, s_hairline);
        painter.DrawText(168, 11, "chatter", s_brand);
        painter.FillBox(new(ColumnLeft, 9, ColumnLeft + 420, 47), 19, new ColorRgba8(60, 70, 90, 26));
        painter.DrawIcon(icons[6], ColumnLeft + 14, 19, 18, s_icon);
        painter.DrawText(ColumnLeft + 42, 18, "Search people, places and words", s_small);
        for (var i = 0; i < 4; i++)
        {
            painter.DrawIcon(icons[i * 3 + 2], 1180 + i * 48, 17, 22, s_dark);
        }
        painter.DrawButton(RectF64.FromSize(1244, 8, 18, 18), 9, s_heart, "7", s_light);
        painter.DrawImage(SceneImages.CreateAvatar(0, 96), RectF64.FromSize(1368, 10, 36, 36), 18);
    }

    private static void DrawMenu(WebPainter painter, GeometryPath[] icons)
    {
        string[] items = ["Home", "Discover", "Messages", "Groups", "Saved", "Photos", "Events", "Profile"];
        for (var i = 0; i < items.Length; i++)
        {
            painter.DrawIcon(icons[i + 1], 0, i * 46 + 2, 24, i == 0 ? s_accent : s_icon);
            painter.DrawText(38, i * 46 + 1, i == 0 ? "*" + items[i] + "*" : items[i], s_menu);
        }
        painter.DrawButton(new(0, 384, 200, 428), 22, s_accent, "Write a post", s_light);
    }

    private static void DrawStories(WebPainter painter)
    {
        painter.DrawBox(new(0, 0, ColumnWidth, 138), 12, s_white, s_line);
        painter.Canvas.BeginClip(new(0, 0, ColumnWidth, 138), 12, Matrix3x2F64.Identity);
        for (var i = 0; i < 9; i++)
        {
            var place = Matrix3x2F64.CreateTranslation(18 + i * 88, 16);
            if (i > 0)
            {
                painter.Canvas.FillRoundedRect(new(0, 0, 72, 72), 36, s_ring, place);
                painter.Canvas.FillEllipse(new(3, 3, 69, 69), s_white, place);
            }
            painter.DrawImage(SceneImages.CreateAvatar(i, 144), RectF64.FromSize(24 + i * 88, 22, 60, 60), 30);
            painter.DrawText(14 + i * 88, 96, SceneText.CreateText(4000 + i, 1).TrimEnd('.'), s_small, 80, 1, TextAlignment.Center);
        }
        painter.Canvas.EndClip();
    }

    private static void DrawSide(WebPainter painter)
    {
        painter.DrawBox(new(0, 0, 320, 440), 12, s_white, s_line);
        painter.DrawText(18, 14, "What people talk about", s_heading);
        for (var i = 0; i < 8; i++)
        {
            painter.DrawText(18, 52 + i * 48, "*#" + SceneText.CreateText(4100 + i, 1).TrimEnd('.').ToLowerInvariant() + "*", s_text);
            painter.DrawText(18, 74 + i * 48, (900 + i * 7919 % 6100).ToString("N0", CultureInfo.InvariantCulture) + " posts today", s_small);
        }
        painter.DrawBox(new(0, 456, 320, 660), 12, s_white, s_line);
        painter.DrawText(18, 470, "Messages", s_heading);
        for (var i = 0; i < 3; i++)
        {
            painter.DrawImage(SceneImages.CreateAvatar(i + 9, 96), RectF64.FromSize(18, 506 + i * 48, 38, 38), 19);
            painter.DrawText(66, 504 + i * 48, SceneText.CreateText(4200 + i, 2).TrimEnd('.'), s_name);
            if (i < 2)
            {
                painter.DrawText(66, 524 + i * 48, SceneText.CreateText(4300 + i, 9), s_small, 236, 1);
            }
        }
    }

    // Draws a post and returns its height.
    private double DrawPost(WebPainter painter, GeometryPath[] icons, int index)
    {
        // How high it is comes from its text and its photos, and the box has to be below both.
        var text = index < s_texts.Length ? s_texts[index] : SceneText.CreateText(4400 + index, 18 + index * 7 % 50) + (index % 3 == 0 ? " [#words] 😀" : "");
        var layout = painter.CreateText(text, s_text, ColumnWidth - 40);
        var imageCount = index == FilmPost ? 0 : new[] { 0, 0, 1, 3, 0, 0, 2, 0, 1, 0, 0, 4 }[index % 12];
        var hasFilm = index == FilmPost;
        var photos = RectF64.FromSize(20, 78 + layout.Height, ColumnWidth - 40, imageCount switch { 0 => hasFilm ? 315 : 0, 1 => 340, 2 => 250, _ => 380 });
        var hasQuote = index % 5 == 4;
        var height = photos.Bottom + (hasQuote ? 92 : 0) + 56;
        painter.DrawBox(new(0, 0, ColumnWidth, height), 12, s_white, s_line);

        var random = new RandomNumbers(index);
        painter.DrawImage(SceneImages.CreateAvatar(index % 14, 96), RectF64.FromSize(20, 16, 44, 44), 22);
        painter.DrawText(76, 16, SceneText.CreateText(4500 + index, 2).TrimEnd('.'), s_name);
        painter.DrawText(76, 38, string.Create(CultureInfo.InvariantCulture, $"@reader{random.NextInt(900) + 100} · {1 + index} h"), s_small);
        painter.Canvas.DrawText(layout, Matrix3x2F64.CreateTranslation(20, 70));
        if (hasFilm)
        {
            _filmPlace = photos;
        }
        DrawPhotos(painter, photos, index, imageCount);
        if (hasQuote)
        {
            painter.DrawBox(new(20, photos.Bottom + 8, ColumnWidth - 20, photos.Bottom + 88), 10, s_white, s_line);
            painter.DrawImage(SceneImages.CreateAvatar(index % 9, 96), RectF64.FromSize(34, photos.Bottom + 20, 22, 22), 11);
            painter.DrawText(64, photos.Bottom + 20, SceneText.CreateText(4600 + index, 2).TrimEnd('.'), s_name);
            painter.DrawText(34, photos.Bottom + 48, SceneText.CreateText(4700 + index, 14), s_small, ColumnWidth - 70, 2);
        }
        painter.FillBox(new(20, height - 45, ColumnWidth - 20, height - 44), 0, s_soft);
        for (var i = 0; i < 4; i++)
        {
            // The heart of the first post is in the tree
            if (index != 0 || i != 0)
            {
                painter.DrawIcon(icons[i * 2 + 2], 20 + i * 146, height - 32, 18, s_icon);
            }
            painter.DrawText(46 + i * 146, height - 32, random.NextInt(1400).ToString("N0", CultureInfo.InvariantCulture), s_small);
        }
        return height;
    }

    // Up to four photos beside each other, in one clip with round corners, and each one in its own.
    private static void DrawPhotos(WebPainter painter, RectF64 place, int index, int count)
    {
        if (count == 0)
        {
            return;
        }
        painter.Canvas.BeginClip(place, 12, Matrix3x2F64.Identity);
        var (halfWidth, halfHeight) = ((place.Width - 4) / 2, (place.Height - 4) / 2);
        for (var i = 0; i < count; i++)
        {
            var (isWide, isTall) = (count == 1, count < 3 || (count == 3 && i == 0));
            var column = isTall ? i : count == 3 ? 1 : i % 2;
            var row = isTall ? 0 : count == 3 ? i - 1 : i / 2;
            var photo = RectF64.FromSize(place.Left + column * (halfWidth + 4), place.Top + row * (halfHeight + 4), isWide ? place.Width : halfWidth, isTall ? place.Height : halfHeight);
            painter.DrawImage(SceneImages.CreatePhoto(400 + index * 4 + i, isWide ? 960 : 600, isWide ? 640 : isTall ? 720 : 450), photo, 0);
        }
        painter.Canvas.EndClip();
    }
}
