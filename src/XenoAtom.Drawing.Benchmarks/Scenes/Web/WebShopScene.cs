namespace XenoAtom.Drawing.Benchmarks.Scenes.Web;

/// <summary>
/// The first page of a shop: 70 images of all sizes. A carousel, circles with the departments, the logos of brands in gray, a column with filters and 48 cards with a shadow,
/// an image, stars and prices. While it moves, the carousel goes on, and the pointer goes over the cards: the image of a card grows and its shadow gets deeper.
/// </summary>
internal sealed class WebShopScene : WebScene, IScrollingPage
{
    private const double Left = 128;
    private const double PageWidth = 1280;
    private const int ColumnCount = 5;
    private const int CardCount = 48;
    private const double CardWidth = 196;
    private const double CardHeight = 344;
    private const double CardsLeft = Left + 240;
    private const double CardsTop = 796;
    private const double ImageHeight = 180;

    // The window shows the lower part of the carousel and one and a half rows of cards.
    private const double Start = 260;

    private static readonly SceneColor s_page = new ColorRgba8(243, 244, 246);
    private static readonly SceneColor s_white = new ColorRgba8(255, 255, 255);
    private static readonly SceneColor s_line = new ColorRgba8(224, 227, 232);
    private static readonly SceneColor s_dark = new ColorRgba8(24, 40, 52);
    private static readonly SceneColor s_accent = new ColorRgba8(0, 122, 104);
    private static readonly SceneColor s_sale = new ColorRgba8(204, 32, 52);
    private static readonly SceneColor s_star = new ColorRgba8(240, 160, 24);
    private static readonly SceneColor s_icon = new ColorRgba8(96, 104, 116);
    private static readonly SceneColor s_shadow = new ColorRgba8(16, 24, 40, 36);
    private static readonly SceneColor s_deepShadow = new ColorRgba8(16, 24, 40, 70);
    private static readonly SceneColor s_veil = new ColorRgba8(255, 255, 255, 120);

    private static readonly WebStyle s_brand = new(26, new(255, 255, 255)) { Family = WebFamily.Condensed, Weight = 800 };
    private static readonly WebStyle s_menu = new(14, new(226, 232, 238));
    private static readonly WebStyle s_hero = new(46, new(255, 255, 255)) { Family = WebFamily.Condensed, Weight = 800, LineHeight = 1.1 };
    private static readonly WebStyle s_heroText = new(18, new(236, 240, 244));
    private static readonly WebStyle s_heading = new(24, new(24, 32, 44)) { Weight = 700 };
    private static readonly WebStyle s_filter = new(14, new(52, 60, 72)) { LineHeight = 1.5 };
    private static readonly WebStyle s_title = new(14, new(32, 40, 52)) { LineHeight = 1.35 };
    private static readonly WebStyle s_small = new(12, new(108, 116, 128));
    private static readonly WebStyle s_price = new(20, new(24, 32, 44)) { Weight = 700 };
    private static readonly WebStyle s_oldPrice = new(13, new(108, 116, 128)) { Decorations = Text.TextDecorations.Strikethrough };
    private static readonly WebStyle s_button = new(13, new(255, 255, 255)) { Weight = 600 };
    private static readonly WebStyle s_logo = new(26, new(180, 60, 40)) { Family = WebFamily.Condensed, Weight = 900 };

    // The text of a slide is light, on a gradient that makes the photo darker.
    private static readonly LinearGradient s_scrim = new(new(0, 0), new(PageWidth * 0.7, 0), [new(0, new ColorRgba8(8, 16, 28, 200)), new(1, new ColorRgba8(8, 16, 28, 0))]) { Interpolation = ColorInterpolation.EncodedSrgb };
    private static readonly LinearGradient s_banner = new(new(0, 0), new(0, 1), [new(0, new ColorRgba8(18, 140, 120)), new(1, new ColorRgba8(0, 104, 88))]) { Interpolation = ColorInterpolation.EncodedSrgb, Transform = Matrix3x2F64.CreateScale(1, 36) };

    private object _header = null!;
    private object _departments = null!;
    private object _filters = null!;
    private object _logos = null!;
    private object _footer = null!;
    private readonly (Bitmap Image, object Text)[] _slides = new (Bitmap, object)[3];
    private readonly (Bitmap Image, object Text)[] _cards = new (Bitmap, object)[CardCount];
    private ImagePattern _tiles = null!;

    public override string Name => "Web shop";

    protected override void Load(WebPainter painter)
    {
        var icons = SceneIcons.Create(24);
        _tiles = new ImagePattern(SceneImages.CreateTile(5, 64, 0.12)) { TileX = ImageTile.Repeat, TileY = ImageTile.Repeat, Transform = Matrix3x2F64.CreateScale(0.5) };
        _header = painter.Record(() => DrawHeader(painter, icons));
        _departments = painter.Record(() => DrawDepartments(painter));
        _filters = painter.Record(() => DrawFilters(painter));
        _logos = painter.Record(() => DrawLogos(painter, icons));
        _footer = painter.Record(() => DrawFooter(painter));
        string[] titles = ["Light for long evenings", "Everything for a small garden", "Chairs that wait for you"];
        for (var i = 0; i < _slides.Length; i++)
        {
            _slides[i] = (SceneImages.CreatePhoto(100 + i, 1600, 450), painter.Record(() =>
            {
                painter.DrawText(56, 96, titles[i], s_hero, 420, 2);
                painter.DrawText(56, 214, SceneText.CreateText(700 + i, 14), s_heroText, 400, 2);
                painter.DrawButton(new(56, 282, 206, 322), 20, s_accent, "Have a look", s_button);
            }));
        }
        for (var i = 0; i < _cards.Length; i++)
        {
            // Every shop has photos of other sizes, as the people who sell things have made them
            var (width, height) = (320 + i % 4 * 40, 320 + i % 3 * 48);
            _cards[i] = (SceneImages.CreateProduct(200 + i, width, height), painter.Record(() => DrawCard(painter, icons, i)));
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
        canvas.FillTiles(new(0, 0, ViewWidth, 3700), _tiles, At(0, -scroll));
        DrawCarousel(canvas, frame.Index, 116 - scroll);
        canvas.Draw(_departments, At(0, 500 - scroll));

        // Gray until the pointer is over them. An engine draws them into a layer for this.
        canvas.BeginSaturatedLayer(new(Left, 0, Left + PageWidth, 72), 0, At(0, 694 - scroll));
        canvas.Draw(_logos, At(0, 694 - scroll));
        canvas.EndLayer();
        canvas.Draw(_filters, At(Left, CardsTop - scroll));

        // Each card is there for 30 frames, and the pointer goes from one to the next.
        var hovered = frame.Index == 0 ? -1 : frame.Index / 30 % 10;
        for (var i = 0; i < _cards.Length; i++)
        {
            DrawCard(canvas, i, scroll, i == hovered ? Ease(Math.Min(1, frame.Index % 30 / 10.0)) : 0);
        }
        canvas.Draw(_footer, At(0, CardsTop + (CardCount + ColumnCount - 1) / ColumnCount * (CardHeight + 14) + 30 - scroll));
    }

    public void DrawFixed(SceneCanvas canvas, SceneFrame frame) => canvas.Draw(_header, At(0, 0));

    // The slides stand beside each other and move together. The clip shows one of them.
    private void DrawCarousel(SceneCanvas canvas, int index, double top)
    {
        var view = new RectF64(0, 0, PageWidth, 360);
        canvas.BeginClip(view, 14, At(Left, top));
        var place = index / 60 % _slides.Length + Ease(Math.Clamp(index % 60 / 30.0 - 0.1, 0, 1));
        for (var i = 0; i <= _slides.Length; i++)
        {
            var x = (i - place) * PageWidth;
            if (Math.Abs(x) < PageWidth)
            {
                var (image, text) = _slides[i % _slides.Length];
                canvas.DrawImage(image, view, At(Left + x, top));
                canvas.FillRoundedRect(view, 0, s_scrim, At(Left + x, top));
                canvas.Draw(text, At(Left + x, top));
            }
        }
        canvas.EndClip();
        for (var i = 0; i < _slides.Length; i++)
        {
            canvas.FillEllipse(new(0, 0, 10, 10), i == (int)(place + 0.5) % _slides.Length ? s_white : s_veil, At(Left + PageWidth / 2 - 30 + i * 22, top + 336));
        }
    }

    // The shadow and the image are in the tree because they change under the pointer. The rest of a card is a picture.
    private void DrawCard(SceneCanvas canvas, int index, double scroll, double hover)
    {
        var place = At(CardsLeft + index % ColumnCount * (CardWidth + 14), CardsTop + index / ColumnCount * (CardHeight + 14) - 4 * hover - scroll);
        var card = new RectF64(0, 0, CardWidth, CardHeight);

        // Whole steps, so that Skia makes only a few blurs
        canvas.DrawShadow(new(0, 2 + 6 * hover, CardWidth, CardHeight + 2 + 6 * hover), 10, 4 + Math.Round(8 * hover), hover > 0 ? s_deepShadow : s_shadow, place);
        canvas.FillRoundedRect(card, 10, s_white, place);
        canvas.BeginClip(card, 10, place);
        canvas.BeginClip(new(0, 0, CardWidth, ImageHeight), 0, place);
        var (image, content) = _cards[index];
        var grown = 1 + 0.08 * hover;
        var (width, height) = (CardWidth * grown, ImageHeight * grown);
        canvas.DrawImage(image, WebPainter.Cover(image, RectF64.FromSize((CardWidth - width) / 2, (ImageHeight - height) / 2, width, height)), place);
        canvas.EndClip();
        canvas.EndClip();
        canvas.Draw(content, place);
    }

    private static void DrawHeader(WebPainter painter, GeometryPath[] icons)
    {
        painter.FillBox(new(0, 0, ViewWidth, 64), 0, s_dark);
        painter.Canvas.FillRoundedRect(new(0, 64, ViewWidth, 100), 0, s_banner, Matrix3x2F64.Identity);
        painter.DrawIcon(icons[12], Left, 18, 28, s_star);
        painter.DrawText(Left + 38, 14, "Lamp & Leaf", s_brand);
        painter.FillBox(new(360, 12, 980, 52), 20, s_white);
        painter.DrawText(384, 22, "Search in 12,480 things", s_title);
        painter.FillBox(new(920, 12, 980, 52), 20, s_accent);
        painter.DrawIcon(icons[6], 940, 22, 20, s_white);
        string[] items = ["Account", "Orders", "Basket"];
        for (var i = 0; i < items.Length; i++)
        {
            painter.DrawIcon(icons[i * 5 + 2], 1060 + i * 124, 22, 20, s_white);
            painter.DrawText(1088 + i * 124, 22, items[i], s_menu);
        }
        painter.DrawButton(new(1380, 8, 1402, 26), 9, s_sale, "3", s_button);
        string[] departments = ["All departments", "New", "Lamps", "Garden", "Kitchen", "Chairs", "Books", "Toys", "Tools", "Offers of the week"];
        var x = Left;
        foreach (var department in departments)
        {
            var layout = painter.CreateText(department, s_menu);
            painter.Canvas.DrawText(layout, Matrix3x2F64.CreateTranslation(x, 72));
            x += layout.Width + 34;
        }
    }

    private static void DrawDepartments(WebPainter painter)
    {
        string[] names = ["Lamps", "Garden", "Kitchen", "Chairs", "Books", "Toys", "Tools", "Paper", "Music", "Bags"];
        for (var i = 0; i < names.Length; i++)
        {
            var circle = RectF64.FromSize(Left + 16 + i * 128, 6, 96, 96);
            painter.DrawImage(SceneImages.CreateProduct(150 + i, 192, 192), circle, 48);
            painter.Canvas.StrokeRoundedRect(circle, 48, 2, s_white, Matrix3x2F64.Identity);
            painter.DrawText(circle.Left - 16, 114, names[i], s_title, 128, 1, Text.TextAlignment.Center);
        }
        painter.DrawText(Left, 156, "Brands that our customers like", s_heading);
    }

    private static void DrawLogos(WebPainter painter, GeometryPath[] icons)
    {
        string[] names = ["NORDLYS", "Papier & Co", "tre fire", "HOLM", "Vela", "Osterfeld", "miru"];
        for (var i = 0; i < names.Length; i++)
        {
            painter.DrawIcon(icons[i + 8], Left + i * 184, 20, 32, SceneImages.GetColor(40 + i));
            painter.DrawText(Left + 40 + i * 184, 18, names[i], s_logo);
        }
        painter.DrawImage(SceneImages.CreateProduct(170, 72, 72), new(Left + PageWidth - 36, 18, Left + PageWidth, 54), 4);
    }

    private static void DrawFilters(WebPainter painter)
    {
        painter.DrawBox(new(0, 0, 220, 1000), 10, s_white, s_line);
        string[] groups = ["Department", "Price", "Color", "Material", "Delivery"];
        var y = 18.0;
        for (var group = 0; group < groups.Length; group++)
        {
            y += painter.DrawText(18, y, "*" + groups[group] + "*", s_filter) + 8;
            for (var i = 0; i < 6; i++)
            {
                var isChecked = (group + i) % 4 == 0;
                painter.DrawBox(RectF64.FromSize(18, y + 2, 16, 16), 3, isChecked ? s_accent : s_white, isChecked ? s_accent : s_icon);
                if (group == 2)
                {
                    painter.FillBox(RectF64.FromSize(42, y + 2, 16, 16), 8, SceneImages.GetColor(60 + i));
                }
                painter.DrawText(group == 2 ? 66 : 44, y, SceneText.CreateText(800 + group * 6 + i, 1).TrimEnd('.'), s_filter);
                painter.DrawText(150, y + 2, (10 + (group * 37 + i * 91) % 400).ToString(System.Globalization.CultureInfo.InvariantCulture), s_small, 52, 1, Text.TextAlignment.End);
                y += 24;
            }
            y += 16;
            painter.FillBox(new(18, y - 8, 202, y - 7), 0, s_line);
        }
    }

    private static void DrawCard(WebPainter painter, GeometryPath[] icons, int index)
    {
        var random = new Testing.RandomNumbers(index);
        if (index % 3 == 0)
        {
            painter.DrawButton(new(10, 10, 58, 30), 4, s_sale, index % 2 == 0 ? "-20 %" : "-35 %", s_button);
        }
        painter.FillBox(new(CardWidth - 38, 10, CardWidth - 10, 38), 14, s_white);
        painter.DrawIcon(icons[2], CardWidth - 32, 17, 16, index % 7 == 2 ? s_sale : s_icon);
        painter.DrawText(12, ImageHeight + 10, SceneText.CreateText(900 + index, 11), s_title, CardWidth - 24, 2);
        for (var star = 0; star < 5; star++)
        {
            painter.DrawIcon(icons[1], 12 + star * 16, ImageHeight + 54, 14, star < 3 + random.NextInt(3) ? s_star : s_line);
        }
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        painter.DrawText(98, ImageHeight + 52, string.Create(culture, $"({random.NextInt(2000)})"), s_small);
        var price = painter.CreateText(string.Create(culture, $"€{5 + random.NextInt(240)}.{random.NextInt(90) + 10}"), s_price);
        painter.Canvas.DrawText(price, Matrix3x2F64.CreateTranslation(12, ImageHeight + 76));
        if (index % 3 == 0)
        {
            painter.DrawText(20 + price.Width, ImageHeight + 83, string.Create(culture, $"€{250 + random.NextInt(90)}.00"), s_oldPrice);
        }
        painter.DrawText(12, ImageHeight + 106, index % 4 == 0 ? "Only 3 left" : "Arrives on Thursday", s_small);
        painter.DrawButton(new(12, CardHeight - 40, CardWidth - 12, CardHeight - 10), 15, s_accent, "Add to basket", s_button);
    }

    private static void DrawFooter(WebPainter painter)
    {
        painter.FillBox(new(0, 0, ViewWidth, 360), 0, s_dark);
        for (var i = 0; i < 24; i++)
        {
            painter.DrawText(Left + i / 6 * 320, 40 + i % 6 * 30, SceneText.CreateText(1000 + i, 4), s_menu);
        }
        painter.DrawText(Left, 260, SceneText.CreateText(1100, 80), s_small, PageWidth);
    }
}
