using XenoAtom.Drawing.Text;

namespace XenoAtom.Drawing.Benchmarks.Scenes.Web;

/// <summary>
/// A long article: 2,300 words in ten sections with titles, links, code, quotes, tables and images, between a list of its contents that stays where it is, and a column
/// with an advertisement. The header stays on top. While it moves, a bar shows how much is read, a mark goes through the contents, and an image fades in.
/// </summary>
internal sealed class WebArticleScene : WebScene, IScrollingPage
{
    private const double Left = 408;
    private const double ColumnWidth = 720;

    // The window shows the end of the large image and the start of the text, as after a first turn of the wheel.
    private const double Start = 330;

    private static readonly SceneColor s_page = new ColorRgba8(255, 255, 255);
    private static readonly SceneColor s_soft = new ColorRgba8(246, 247, 249);
    private static readonly SceneColor s_line = new ColorRgba8(222, 225, 230);
    private static readonly SceneColor s_accent = new ColorRgba8(196, 62, 28);
    private static readonly SceneColor s_white = new ColorRgba8(255, 255, 255);

    private static readonly WebStyle s_brand = new(24, new(24, 26, 32)) { Family = WebFamily.Condensed, Weight = 800 };
    private static readonly WebStyle s_menu = new(15, new(60, 66, 76)) { Weight = 500 };
    private static readonly WebStyle s_button = new(15, new(255, 255, 255)) { Weight = 600 };
    private static readonly WebStyle s_title = new(52, new(20, 22, 28)) { Family = WebFamily.Condensed, Weight = 800, LineHeight = 1.12, LetterSpacing = -0.5 };
    private static readonly WebStyle s_intro = new(23, new(80, 86, 98)) { LineHeight = 1.45 };
    private static readonly WebStyle s_heading = new(32, new(20, 22, 28)) { Family = WebFamily.Condensed, Weight = 700, LineHeight = 1.2 };
    private static readonly WebStyle s_text = new(19, new(40, 44, 52)) { LineHeight = 1.65 };
    private static readonly WebStyle s_quote = new(25, new(60, 40, 34)) { Weight = 300, LineHeight = 1.4 };
    private static readonly WebStyle s_code = new(15, new(214, 222, 235)) { Family = WebFamily.Mono, LineHeight = 1.6 };
    private static readonly WebStyle s_small = new(14, new(104, 110, 122));
    private static readonly WebStyle s_smallStrong = new(14, new(40, 44, 52)) { Weight = 700 };
    private static readonly WebStyle s_label = new(12, new(104, 110, 122)) { Weight = 700, LetterSpacing = 1.2 };

    private static readonly (string Title, string First, string Second)[] s_sections =
    [
        ("A page is a stack of paper", "Before a letter is drawn, somebody has to decide *what lies on top of what*. A page starts as a tree of boxes, and the tree says who contains whom. The order in which they are painted is [another tree], and most of the surprises on a page come from the difference between the two.",
            "Think of it as sheets of paper on a desk. Most of them are transparent, some have a hole, and a few are glass that blurs all below it. Moving a sheet is cheap. *Writing on it again* is not, so a good engine tries to move the sheets and to leave the ink alone."),
        ("Text is most of the work", "On the median page, more than half of all shapes are letters. Each of them is an outline with 20 to 40 curves, and at the size of this text it covers about a hundred pixels. Nobody draws these curves in each frame: they are drawn once, kept as a small image, and [copied from then on].",
            "This works as long as the size stays the same. When a title grows slowly, each frame needs new images, and the cache that was such a good idea becomes a bucket with a hole. So large letters go another way, as *shapes like all others*."),
        ("The first frame is the hard one", "A reader waits for the first frame and never notices the second one. At that moment, nothing is in any cache: the fonts have just arrived, the images are decoded for the first time, and the compiler of the driver would like to have [a word with us] about the shaders.",
            "Two things help. The first is to *do less*: what is far below the window can wait. The second is to know all the shaders before the page comes, and to have only a few of them. A renderer that writes a new one for each kind of box will stop exactly when somebody looks."),
        ("Scrolling is not an animation", "When the page scrolls, everything moves by the same distance, and nearly nothing is new. A strip appears at the bottom, a strip leaves at the top, and between them each pixel is one that the last frame already had, `delta` rows further down.",
            "The exceptions make it interesting: a bar that stays on top, an image that moves at half the speed, and a list of contents like the one beside this text, which *sticks to the window* until its section ends. Each of them cuts the page into parts that move on their own."),
        ("What a shadow costs", "A soft shadow looks like a decoration, but it reads more than it writes. A blur with a radius of 40 pixels asks for thousands of neighbors for each pixel, unless the shape is simple. For a rounded box there is [a formula], and with it the price falls to that of a gradient.",
            "For anything else, the shape is drawn into a small image first, and the blur runs over it twice: once along the rows, and once along the columns. The larger the blur, the smaller this image can be, because *nobody can see* what the blur has already hidden."),
        ("Layers cost memory", "Opacity on a group is the classic reason for a layer. The children are drawn into an empty image, and the image is then mixed with the page. For a card of 300 by 400 points on a sharp screen this takes 1.9 megabytes, and a page with *forty of them* needs more memory than all its photos.",
            "Often there is no need for it. If the children do not overlap, each of them can take the opacity by itself, and the result is the same to the last bit. An engine that checks this saves [nearly all of its layers]. The check takes a few comparisons, and the layer takes a pass over the target."),
        ("Clips inside of clips", "A rounded card holds a list, the list holds a row, and the row holds a name that is too long. That makes three clips for one word. Most of them cut nothing: the word ends *long before the border* of the card, and only at the corners does the outermost clip change a pixel.",
            "So the question for each shape is never which clips it is in, but which of them it touches. The answer is usually none, and the cheapest clip is the one that is gone before `Begin()` returns."),
        ("Images arrive in all sizes", "The median image of the web is a quarter of a megapixel, the icon beside it has 32 by 32 pixels, and the photo on top of a page has two million. They are cut, scaled and rounded by the same three lines of a style sheet, and they come [in no order at all].",
            "An image that is shown smaller than it is needs smaller copies of itself, or its details start to flicker while the page scrolls. Making them takes a third more memory and *one pass over the pixels*, best before the image is needed for the first time."),
        ("Measure what a reader sees", "It is easy to measure a frame that never happens: a thousand boxes, all visible, all changed. Real pages are different. Nearly all of a page lies outside of the window, nearly all of the rest stays as it was, and [the interesting numbers] are small ones.",
            "So this is what we count: the time of the first frame, of a frame in which nothing changes, of one that scrolls, and of one in which *something small moves*. The last one is the most common of all, and the one that decides how long a battery lasts."),
        ("What is left", "Every renderer is a list of things that it does not do. It does not draw what is covered, what is outside, or what is still there from the last frame. After all of this is left out, the rest is a few hundred quads, and [any computer] can draw them before the screen asks for the next picture.",
            "The art is in the leaving out, and in doing it *without a mistake*. A pixel that is drawn twice costs a little time. A pixel that is not drawn is a hole in the page, and readers are very good at finding holes."),
    ];

    private static readonly string[] s_table = ["Kind of frame|Shapes|Changed|Time", "First|11,482|100 %|14.2 ms", "Still|11,482|0 %|0.1 ms", "Scrolled|11,540|3.1 %|0.9 ms", "Moved|11,482|0.4 %|0.6 ms", "Resized|12,031|100 %|9.7 ms"];

    private object _header = null!;
    private object _title = null!;
    private object _contents = null!;
    private object _aside = null!;
    private (object Picture, double Top)[] _parts = [];
    private Bitmap _photo = null!;

    public override string Name => "Web article";

    protected override void Load(WebPainter painter)
    {
        var icons = SceneIcons.Create(16);
        _photo = SceneImages.CreatePhoto(1, 1440, 810);
        _header = painter.Record(() => DrawHeader(painter, icons));
        _title = painter.Record(() => DrawTitle(painter));
        _contents = painter.Record(() => DrawContents(painter));
        _aside = painter.Record(() => DrawAside(painter));
        _parts = new (object, double)[s_sections.Length + 1];
        var top = 870.0;
        for (var i = 0; i < _parts.Length; i++)
        {
            var height = 0.0;
            _parts[i] = (painter.Record(() => height = i < s_sections.Length ? DrawSection(painter, i) : DrawFooter(painter, icons)), top);
            top += height;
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
        canvas.Draw(_title, At(0, -scroll));

        // The image fades in after it was loaded.
        var photo = RectF64.FromSize(Left, 390, ColumnWidth, 405);
        var isFading = BeginFade(canvas, photo, GetOpacity(frame.Index, 40), At(0, -scroll));
        canvas.BeginClip(photo, 12, At(0, -scroll));
        canvas.DrawImage(_photo, photo, At(0, -scroll));
        canvas.EndClip();
        EndFade(canvas, isFading);

        foreach (var (picture, top) in _parts)
        {
            canvas.Draw(picture, At(0, top - scroll));
        }
    }

    public void DrawFixed(SceneCanvas canvas, SceneFrame frame)
    {
        var scroll = Start + frame.Scroll / Scale;
        canvas.Draw(_aside, At(1200, Math.Max(96, 390 - scroll)));

        // The contents, with the mark that glides from one title to the next
        var contents = Math.Max(96, 390 - scroll);
        canvas.Draw(_contents, At(96, contents));
        var section = frame.Index / 20 % s_sections.Length + Ease(GetProgress(frame.Index, 20));
        canvas.FillRoundedRect(new(0, 0, 3, 28), 1.5, s_accent, At(96, contents + 36 + 36 * section));

        canvas.Draw(_header, At(0, 0));
        canvas.FillRect(new(0, 0, ViewWidth * (0.12 + scroll / 9000 + 0.3 * GetProgress(frame.Index, 200)), 3), s_accent, At(0, 61));
    }

    private static void DrawHeader(WebPainter painter, GeometryPath[] icons)
    {
        painter.FillBox(new(0, 0, ViewWidth, 64), 0, s_white);
        painter.FillBox(new(0, 63, ViewWidth, 64), 0, s_line);
        painter.DrawIcon(icons[1], 96, 18, 28, s_accent);
        painter.DrawText(134, 15, "The Even Edge", s_brand);
        string[] items = ["Articles", "Notes", "Pictures", "Tools", "About"];
        for (var i = 0; i < items.Length; i++)
        {
            painter.DrawText(408 + i * 92, 21, items[i], s_menu);
        }
        painter.DrawBox(new(968, 14, 1228, 50), 18, s_soft, s_line);
        painter.DrawIcon(icons[6], 982, 23, 18, new ColorRgba8(130, 136, 148));
        painter.DrawText(1008, 22, "Search 214 articles", s_small);
        painter.DrawButton(new(1300, 14, 1440, 50), 18, s_accent, "Subscribe", s_button);
    }

    private static void DrawTitle(WebPainter painter)
    {
        painter.DrawText(Left, 112, "DRAWING", s_label);
        var height = painter.DrawText(Left, 134, "How a page becomes a picture, sixty times each second", s_title, ColumnWidth, 2);
        painter.DrawText(Left, 146 + height, "Between a tree of boxes and the light of a screen lie eight milliseconds. A walk through them, with numbers.", s_intro, ColumnWidth, 2);
        painter.DrawImage(SceneImages.CreateAvatar(3, 96), RectF64.FromSize(Left, 334, 40, 40), 20);
        painter.DrawText(Left + 52, 334, "*Mira Holt*", s_small);
        painter.DrawText(Left + 52, 354, "12 March · 11 minutes to read · 48 comments", s_small);
        painter.DrawText(Left, 806, "The light of a screen comes from three small lamps for each pixel. Picture: computed for this page", s_small, ColumnWidth);
    }

    private static void DrawContents(WebPainter painter)
    {
        painter.DrawText(0, 0, "IN THIS ARTICLE", s_label);
        painter.FillBox(new(1, 36, 2, 36 + 36 * s_sections.Length), 0, s_line);
        for (var i = 0; i < s_sections.Length; i++)
        {
            painter.DrawText(18, 40 + i * 36, s_sections[i].Title, i == 0 ? s_smallStrong : s_small, 230, 1);
        }
    }

    private static void DrawAside(WebPainter painter)
    {
        painter.DrawText(0, 0, "ADVERTISEMENT", s_label);
        painter.DrawImage(SceneImages.CreateProduct(77, 480, 400), new(0, 26, 240, 226), 8);
        painter.DrawText(0, 238, "*A lamp that knows when you read.* Warm light in the evening, and none at midnight.", s_small, 240);
        painter.DrawButton(new(0, 310, 240, 346), 6, new ColorRgba8(38, 44, 60), "Have a look", s_button);
        painter.FillBox(new(0, 372, 240, 373), 0, s_line);
        painter.DrawText(0, 392, "MOST READ", s_label);
        for (var i = 0; i < 5; i++)
        {
            painter.DrawImage(SceneImages.CreatePhoto(20 + i, 144, 144), RectF64.FromSize(0, 420 + i * 72, 56, 56), 6);
            painter.DrawText(68, 420 + i * 72, SceneText.CreateText(300 + i, 9), s_smallStrong, 172, 3);
        }
    }

    // Each section has something else between its paragraphs.
    private static double DrawSection(WebPainter painter, int index)
    {
        var (title, first, second) = s_sections[index];
        var y = 34.0;
        y += painter.DrawText(Left, y, title, s_heading, ColumnWidth) + 14;
        y += painter.DrawText(Left, y, first, s_text, ColumnWidth) + 20;
        switch (index % 5)
        {
            case 0:
                var quoteHeight = painter.DrawText(Left + 28, y, "A pixel has no memory. Everything that it seems to remember was drawn again, or left alone on purpose.", s_quote, ColumnWidth - 40);
                painter.FillBox(new(Left, y, Left + 4, y + quoteHeight), 2, s_accent);
                y += quoteHeight + 24;
                break;
            case 1:
                y += DrawCode(painter, y, SceneText.Code.AsSpan(index, 12)) + 24;
                break;
            case 2:
                for (var i = 0; i < 3; i++)
                {
                    painter.DrawImage(SceneImages.CreatePhoto(30 + index * 3 + i, 460, 460), RectF64.FromSize(Left + i * 245, y, 230, 230), 10);
                }
                painter.DrawText(Left, y + 240, "The same place in the morning, at noon and in the evening.", s_small);
                y += 280;
                break;
            case 3:
                painter.DrawImage(SceneImages.CreatePhoto(50 + index, 1200, 675), RectF64.FromSize(Left, y, ColumnWidth, 405), 10);
                painter.DrawText(Left, y + 415, "Rows that stay, and rows that are new.", s_small);
                y += 456;
                break;
            default:
                y += DrawTable(painter, y) + 26;
                break;
        }
        y += painter.DrawText(Left, y, second, s_text, ColumnWidth) + 20;
        string[] items = ["*Leave out* what nobody sees.", "*Keep* what has not changed, and `count` how often that helps.", "*Move* what only moves."];
        for (var i = 0; i < items.Length && index % 2 == 0; i++)
        {
            painter.Canvas.FillEllipse(RectF64.FromSize(Left + 10, y + 13, 6, 6), s_accent, Matrix3x2F64.Identity);
            y += painter.DrawText(Left + 30, y, items[i], s_text, ColumnWidth - 30) + 8;
        }
        return y + painter.DrawText(Left, y + 8, SceneText.CreateText(500 + index, 110), s_text, ColumnWidth) + 28;
    }

    private static double DrawCode(WebPainter painter, double y, ReadOnlySpan<string> lines)
    {
        var height = lines.Length * 24.0 + 36;
        painter.FillBox(RectF64.FromSize(Left, y, ColumnWidth, height), 10, new ColorRgba8(30, 34, 46));

        // The code can scroll to the side, so it has a clip.
        painter.Canvas.BeginClip(RectF64.FromSize(Left + 18, y, ColumnWidth - 36, height), 0, Matrix3x2F64.Identity);
        for (var i = 0; i < lines.Length; i++)
        {
            var color = lines[i].Contains("//", StringComparison.Ordinal) ? new(130, 146, 170) : lines[i].Contains("private", StringComparison.Ordinal) ? new ColorRgba8(150, 200, 255) : s_code.Color;
            painter.DrawPlainText(Left + 24, y + 18 + i * 24, lines[i], s_code.Normal with { Color = color });
        }
        painter.Canvas.EndClip();
        return height;
    }

    private static double DrawTable(WebPainter painter, double y)
    {
        const int rowHeight = 40;
        for (var row = 0; row < s_table.Length; row++)
        {
            var rect = RectF64.FromSize(Left, y + row * rowHeight, ColumnWidth, rowHeight);
            painter.FillBox(rect, 0, row % 2 == 0 ? s_soft : s_page);
            painter.FillBox(new(rect.Left, rect.Bottom - 1, rect.Right, rect.Bottom), 0, s_line);
            var cells = s_table[row].Split('|');
            for (var column = 0; column < cells.Length; column++)
            {
                painter.DrawText(Left + 16 + column * 180, rect.Top + 10, cells[column], row == 0 ? s_smallStrong : s_small, 150, 1, column == 0 ? TextAlignment.Start : TextAlignment.End);
            }
        }
        return s_table.Length * rowHeight;
    }

    private static double DrawFooter(WebPainter painter, GeometryPath[] icons)
    {
        painter.DrawText(Left, 20, "Read next", s_heading);
        for (var i = 0; i < 6; i++)
        {
            var card = RectF64.FromSize(Left - 200 + i % 3 * 380, 80 + i / 3 * 330, 360, 310);
            painter.DrawBox(card, 12, s_page, s_line);
            painter.DrawImage(SceneImages.CreatePhoto(70 + i, 640, 360), new(card.Left + 1, card.Top + 1, card.Right - 1, card.Top + 190), 11);
            painter.DrawText(card.Left + 18, card.Top + 204, SceneText.CreateText(400 + i, 8), s_smallStrong, 324, 2);
            painter.DrawText(card.Left + 18, card.Top + 250, SceneText.CreateText(420 + i, 24), s_small, 324, 2);
        }
        painter.FillBox(new(0, 780, ViewWidth, 1080), 0, new ColorRgba8(28, 31, 40));
        for (var column = 0; column < 4; column++)
        {
            for (var row = 0; row < 6; row++)
            {
                painter.DrawIcon(icons[(column * 6 + row) % 16], 200 + column * 300, 822 + row * 36, 16, new ColorRgba8(120, 128, 146));
                painter.DrawText(226 + column * 300, 820 + row * 36, SceneText.CreateText(600 + column * 6 + row, 3), s_small);
            }
        }
        return 1080;
    }
}
