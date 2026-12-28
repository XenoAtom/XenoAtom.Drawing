using System.Globalization;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Text;

namespace XenoAtom.Drawing.Benchmarks.Scenes.Web;

/// <summary>
/// The page of a product, where everything moves: blurred spots of color, a title with a gradient whose words fly in, cards that grow, a band of names that fades out at both
/// ends, a border whose colors turn, a card that flips, rings that fill, and dust in the light.
/// </summary>
/// <remarks>
/// It uses the ways that an engine has today: a mask is a layer in a layer, and content that grows is recorded once and drawn with another matrix in each frame. So its paths and
/// texts are prepared again for each scale. Plan 12 makes the mask an option of the layer, and can keep the pixels of such content.
/// </remarks>
internal sealed class WebAnimationsScene : WebScene
{
    private const double Left = 128;
    private const double PageWidth = 1280;
    private const double CardWidth = 296;
    private const double CardHeight = 300;
    private const int DustCount = 80;

    private static readonly SceneColor s_page = new ColorRgba8(12, 12, 24);
    private static readonly SceneColor s_white = new ColorRgba8(255, 255, 255);
    private static readonly SceneColor s_card = new ColorRgba8(30, 31, 52);
    private static readonly SceneColor s_cardLine = new ColorRgba8(62, 64, 96);
    private static readonly SceneColor s_track = new ColorRgba8(56, 58, 88);
    private static readonly SceneColor s_shadow = new ColorRgba8(0, 0, 0, 130);
    private static readonly SceneColor[] s_colors = [new ColorRgba8(255, 94, 120), new ColorRgba8(110, 92, 255), new ColorRgba8(40, 200, 190), new ColorRgba8(255, 180, 70)];
    private static readonly SceneColor[] s_spots = [new ColorRgba8(110, 70, 255, 150), new ColorRgba8(255, 70, 130, 130), new ColorRgba8(20, 180, 200, 120), new ColorRgba8(255, 160, 60, 90)];

    private static readonly WebStyle s_brand = new(22, new(255, 255, 255)) { Weight = 700 };
    private static readonly WebStyle s_menu = new(15, new(206, 208, 228));
    private static readonly WebStyle s_title = new(104, new(255, 255, 255)) { Weight = 800, LineHeight = 1.1, LetterSpacing = -3 };
    private static readonly WebStyle s_intro = new(22, new(190, 194, 220)) { LineHeight = 1.5 };
    private static readonly WebStyle s_button = new(17, new(255, 255, 255)) { Weight = 600 };
    private static readonly WebStyle s_name = new(30, new(170, 174, 204)) { Family = WebFamily.Condensed, Weight = 700 };
    private static readonly WebStyle s_cardTitle = new(21, new(255, 255, 255)) { Weight = 700 };
    private static readonly WebStyle s_cardText = new(15, new(182, 186, 210)) { LineHeight = 1.5 };
    private static readonly WebStyle s_heading = new(44, new(255, 255, 255)) { Weight = 700 };
    private static readonly WebStyle s_percent = new(26, new(255, 255, 255)) { Family = WebFamily.Numbers, Weight = 600 };

    private static readonly LinearGradient s_titlePaint = new(new(0, 0), new(1100, 60), [new(0, s_colors[3].Srgb), new(0.35, s_colors[0].Srgb), new(0.7, new ColorRgba8(170, 120, 255)), new(1, s_colors[2].Srgb)]) { Interpolation = ColorSpace.EncodedSrgb };
    private static readonly SweepGradient s_border = new(new(0, 0), [new(0, s_colors[0].Srgb), new(0.33, s_colors[1].Srgb), new(0.66, s_colors[2].Srgb), new(1, s_colors[0].Srgb)]) { Interpolation = ColorSpace.EncodedSrgb };

    // The mask of the band: only its alpha counts.
    private static readonly LinearGradient s_fade = new(new(0, 0), new(PageWidth, 0), [new(0, new ColorRgba8(0, 0, 0, 0)), new(0.15, new ColorRgba8(0, 0, 0, 255)), new(0.85, new ColorRgba8(0, 0, 0, 255)), new(1, new ColorRgba8(0, 0, 0, 0))]) { Interpolation = ColorSpace.EncodedSrgb };

    private static readonly GeometryPath s_ring = new PathBuilder().ArcAround(new(50, 50), 44, -Math.PI / 2, Math.Tau).Build();
    private static readonly Stroke s_ringStroke = new(9) { Cap = LineCap.Round, Dashes = [88 * Math.PI, 88 * Math.PI] };

    private readonly record struct Dust(PointF64 Place, PointF64 Speed, double Size);

    private readonly object[] _cards = new object[8];
    private readonly TextLayout[] _words = new TextLayout[4];
    private readonly TextLayout[] _percents = new TextLayout[4];
    private readonly Dust[] _dust = new Dust[DustCount];
    private object _header = null!;
    private object _intro = null!;
    private object _names = null!;
    private object _front = null!;
    private object _back = null!;
    private object _lower = null!;
    private double _namesWidth;
    private ImagePattern _dots = null!;

    public override string Name => "Web animations";

    protected override void Load(WebPainter painter)
    {
        var (icons, random) = (SceneIcons.Create(24), new RandomNumbers(31));

        // In CSS each of these dots is a gradient that repeats. An engine draws one into an image and repeats that. Plan 12 repeats a picture.
        _dots = new ImagePattern(SceneImages.CreateTile(3, 48, 0.25)) { TileX = ImageTile.Repeat, TileY = ImageTile.Repeat, Transform = Matrix3x2F64.CreateScale(0.5) };
        _header = painter.Record(() => DrawHeader(painter, icons));
        _intro = painter.Record(() =>
        {
            painter.DrawText(0, 0, "Small steps, soft curves, and nothing that jumps. A set of tools for things that move, for people who look twice.", s_intro, 620, 3);
            painter.DrawButton(new(0, 130, 190, 182), 26, s_colors[1], "Start to move", s_button);
            painter.Canvas.StrokeRoundedRect(new(206, 131, 376, 181), 25, 1.5, s_cardLine, Matrix3x2F64.Identity);
            painter.DrawText(240, 144, "See it work", s_button);
        });
        string[] words = ["Motion", "that", "feels", "right"];
        for (var i = 0; i < words.Length; i++)
        {
            _words[i] = painter.CreateText(words[i], s_title);
            _percents[i] = painter.CreateText((40 + i * 17).ToString(CultureInfo.InvariantCulture) + "%", s_percent);
        }
        _names = painter.Record(() => _namesWidth = DrawNames(painter, icons));
        for (var i = 0; i < _cards.Length; i++)
        {
            _cards[i] = painter.Record(() => DrawCard(painter, icons, i));
        }
        _front = painter.Record(() => DrawSide(painter, s_colors[0], "Turn me around", icons[1]));
        _back = painter.Record(() => DrawSide(painter, s_colors[2], "The other side", icons[2]));
        _lower = painter.Record(() =>
        {
            painter.DrawText(Left, 0, "Made of small parts", s_heading);
            for (var i = 0; i < 6; i++)
            {
                painter.DrawImage(SceneImages.CreatePhoto(600 + i, 800, 500), RectF64.FromSize(Left + i % 3 * 432, 90 + i / 3 * 290, 416, 270), 16);
            }
        });
        for (var i = 0; i < _dust.Length; i++)
        {
            _dust[i] = new(new(random.Next(0, ViewWidth), random.Next(0, 640)), new(random.Next(-0.6, 0.6), random.Next(-1.2, -0.2)), random.Next(1.5, 5));
        }
    }

    public override void Draw(SceneCanvas canvas, SceneFrame frame)
    {
        var (index, scroll) = (frame.Index, frame.Scroll / Scale);
        canvas.FillRect(new(0, 0, Width, Height), s_page, Matrix3x2F64.Identity);
        canvas.FillTiles(new(0, 0, ViewWidth, 2000), _dots, At(0, -scroll));

        // Four spots behind the title, with filter: blur(60px)
        canvas.BeginBlurredLayer(new(70, 90, 1490, 490), 60 * Scale, null, At(0, -scroll));
        for (var i = 0; i < s_spots.Length; i++)
        {
            var (sin, cos) = Math.SinCos(index * 0.02 + i * 1.7);
            canvas.FillEllipse(new(-190, -150, 190, 150), s_spots[i], At(330 + i * 300 + 70 * cos, 290 + 50 * sin - scroll));
        }
        canvas.EndLayer();

        for (var i = 0; i < _dust.Length; i++)
        {
            ref readonly var dust = ref _dust[i];
            var place = new PointF64(dust.Place.X + dust.Speed.X * index, (dust.Place.Y + dust.Speed.Y * index) % 640);
            var light = new ColorRgba8(255, 255, 255, (byte)(90 + 60 * Math.Sin(index * 0.1 + i)));
            canvas.FillEllipse(new(0, 0, dust.Size, dust.Size), light, At(place.X, (place.Y < 0 ? place.Y + 640 : place.Y) - scroll));
        }

        DrawTitle(canvas, index, scroll);
        canvas.Draw(_intro, At(Left, 316 - scroll));
        DrawFlip(canvas, index, 1130, 390 - scroll);
        DrawNames(canvas, index, 560 - scroll);

        for (var i = 0; i < _cards.Length; i++)
        {
            DrawCard(canvas, i, index, 660 + i / 4 * (CardHeight + 32) - scroll);
        }
        canvas.Draw(_lower, At(0, 1380 - scroll));
        canvas.Draw(_header, At(0, 0));
    }

    // Each word has its own time to fly in.
    private void DrawTitle(SceneCanvas canvas, int index, double scroll)
    {
        var x = Left;
        for (var i = 0; i < _words.Length; i++)
        {
            var word = _words[i];
            var progress = index % 120 == 0 ? 1 : Ease(Math.Clamp((index % 120 - i * 6) / 24.0, 0, 1));
            var place = At(x, 150 + 60 * (1 - progress) - scroll);
            if (progress > 0)
            {
                var isFading = BeginFade(canvas, new(-20, -10, word.Width + 20, word.Height + 10), progress, place);
                if (i is 0 or 3)
                {
                    canvas.DrawText(word, s_titlePaint, place);
                }
                else
                {
                    canvas.DrawText(word, place);
                }
                EndFade(canvas, isFading);
            }
            x += word.Width + 30;
        }
    }

    // A card that turns around its vertical axis. In CSS its far side is smaller: plan 18 has this perspective, and here it only gets narrow.
    private void DrawFlip(SceneCanvas canvas, int index, double x, double y)
    {
        var turn = Math.Cos(Math.Tau * GetProgress(index, 180));
        var place = new Matrix3x2F64(Math.Abs(turn) * Scale, 0, 0, Scale, (x + 130 - 130 * Math.Abs(turn)) * Scale, y * Scale - 90 * Scale);

        // The border is a large square with a gradient that turns, in a clip that leaves only the border of it.
        canvas.BeginClip(new(-4, -4, 264, 224), 24, place);
        canvas.BeginClipOut(new(0, 0, 260, 220), 20, place);
        canvas.FillRoundedRect(new(-200, -200, 200, 200), 0, s_border, Matrix3x2F64.CreateRotation(index * 0.05) * Matrix3x2F64.CreateTranslation(130, 110) * place);
        canvas.EndClip();
        canvas.EndClip();
        canvas.Draw(turn >= 0 ? _front : _back, place);
    }

    // The names go to the left without an end, and fade out at both sides. What the mask leaves is what both layers have.
    private void DrawNames(SceneCanvas canvas, int index, double y)
    {
        var band = new RectF64(0, 0, PageWidth, 70);
        canvas.BeginLayer(band, 1, BlendMode.SourceOver, At(Left, y));
        canvas.BeginClip(band, 0, At(Left, y));
        canvas.Draw(_names, At(Left - index * 1.5 % _namesWidth, y));
        canvas.EndClip();
        canvas.BeginLayer(band, 1, BlendMode.DestinationIn, At(Left, y));
        canvas.FillRoundedRect(band, 0, s_fade, At(Left, y));
        canvas.EndLayer();
        canvas.EndLayer();
    }

    // The cards grow and fade in one after the other, and the ones that are there breathe a little.
    private void DrawCard(SceneCanvas canvas, int card, int index, double y)
    {
        var progress = index % 120 == 0 ? 1 : Ease(Math.Clamp((index % 120 - 20 - card * 5) / 30.0, 0, 1));
        if (progress <= 0)
        {
            return;
        }
        var scale = 0.8 + 0.2 * progress + (index == 0 ? 0 : 0.01 * Math.Sin(index * 0.08 + card));
        var place = Around(new(Left + card % 4 * (CardWidth + 32) + CardWidth / 2, y + CardHeight / 2), scale, 0, CardWidth, CardHeight);
        var isFading = BeginFade(canvas, new(-60, -60, CardWidth + 60, CardHeight + 90), progress, place);
        canvas.DrawShadow(new(0, 16, CardWidth, CardHeight + 16), 20, 16, s_shadow, place);
        canvas.Draw(_cards[card], place);

        // The rings fill with a dash that is as long as the ring, and starts later and later.
        var ring = Matrix3x2F64.CreateTranslation(CardWidth - 124, 24) * place;
        canvas.Stroke(s_ring, 9, s_track, ring);
        var share = (0.4 + card % 4 * 0.17) * progress;
        canvas.Stroke(s_ring, s_ringStroke with { DashOffset = 88 * Math.PI * (1 - share) }, s_colors[card % 4], ring);
        var percent = _percents[card % 4];
        canvas.DrawText(percent, Matrix3x2F64.CreateTranslation(50 - percent.Width / 2, 50 - percent.Height / 2) * ring);
        EndFade(canvas, isFading);
    }

    private static void DrawHeader(WebPainter painter, GeometryPath[] icons)
    {
        painter.FillBox(new(0, 0, ViewWidth, 68), 0, new ColorRgba8(12, 12, 24, 210));
        painter.DrawIcon(icons[9], Left, 20, 28, s_colors[0]);
        painter.DrawText(Left + 40, 19, "glide", s_brand);
        string[] items = ["Curves", "Springs", "Examples", "Docs", "Prices"];
        for (var i = 0; i < items.Length; i++)
        {
            painter.DrawText(560 + i * 100, 23, items[i], s_menu);
        }
        painter.DrawButton(new(1288, 14, Left + PageWidth, 54), 20, s_colors[1], "Sign in", s_button);
    }

    private static void DrawCard(WebPainter painter, GeometryPath[] icons, int index)
    {
        painter.DrawBox(new(0, 0, CardWidth, CardHeight), 20, s_card, s_cardLine);
        painter.FillBox(RectF64.FromSize(24, 24, 56, 56), 16, s_colors[index % 4]);
        painter.DrawIcon(icons[index + 3], 38, 38, 28, s_white);
        string[] titles = ["Springs", "Curves of time", "Paths", "Scroll", "Groups", "Gestures", "Sound", "Pauses"];
        painter.DrawText(24, 148, titles[index], s_cardTitle);
        painter.DrawText(24, 182, SceneText.CreateText(5000 + index, 24), s_cardText, CardWidth - 48, 4);
    }

    // Draws all names twice, so that the second ones follow the first ones, and returns the width of one row.
    private static double DrawNames(WebPainter painter, GeometryPath[] icons)
    {
        string[] names = ["Nordlys", "Papier & Co", "tre fire", "Holm", "Vela", "Osterfeld", "miru", "Lampe 9", "Even Edge", "Ledgerline"];
        var x = 0.0;
        for (var i = 0; i < names.Length * 2; i++)
        {
            painter.DrawIcon(icons[i % names.Length + 8], x, 18, 30, s_colors[i % names.Length % 4]);
            var layout = painter.CreateText(names[i % names.Length], s_name);
            painter.Canvas.DrawText(layout, Matrix3x2F64.CreateTranslation(x + 42, 12));
            x += layout.Width + 110;
        }
        return x / 2;
    }

    private static void DrawSide(WebPainter painter, SceneColor color, string text, GeometryPath icon)
    {
        painter.FillBox(new(0, 0, 260, 220), 20, color);
        painter.DrawIcon(icon, 98, 40, 64, s_white);
        painter.DrawText(0, 132, text, s_cardTitle, 260, 1, TextAlignment.Center);
        painter.DrawText(20, 166, "Both sides have a text", s_button, 220, 1, TextAlignment.Center);
    }
}
