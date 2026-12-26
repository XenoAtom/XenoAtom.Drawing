using System.Globalization;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Text;

namespace XenoAtom.Drawing.Benchmarks.Scenes.Web;

/// <summary>
/// A page with a game in a canvas of 960 × 600 CSS pixels: hills, 1,000 tiles and 150 figures from one sheet of pixel art, 300 sparks, ten lights that are added to what is below
/// them, and a display with numbers. The page around it has the scores and what the players write. While it moves, all of the canvas is drawn again.
/// </summary>
/// <remarks>
/// A program draws into a canvas with calls, and what it drew before stays. Here, each frame starts from nothing, so the calls go into the tree of the page. Plan 17 has surfaces
/// that keep their pixels, and shapes that are added without a layer.
/// </remarks>
internal sealed class WebGameScene : WebScene
{
    private const double GameLeft = 112;
    private const double GameTop = 96;
    private const double GameWidth = 960;
    private const double GameHeight = 600;
    private const double TileSize = 32;
    private const int ColumnCount = 90;
    private const int RowCount = 11;
    private const int FigureCount = 150;
    private const int SparkCount = 300;
    private const int LightCount = 10;

    private static readonly SceneColor s_page = new ColorRgba8(24, 26, 34);
    private static readonly SceneColor s_panel = new ColorRgba8(36, 39, 52);
    private static readonly SceneColor s_line = new ColorRgba8(58, 62, 80);
    private static readonly SceneColor s_accent = new ColorRgba8(120, 220, 120);
    private static readonly SceneColor s_white = new ColorRgba8(255, 255, 255);
    private static readonly SceneColor s_health = new ColorRgba8(226, 58, 70);
    private static readonly SceneColor s_display = new ColorRgba8(0, 0, 0, 130);
    private static readonly SceneColor s_shadow = new ColorRgba8(0, 0, 0, 160);
    private static readonly SceneColor[] s_hills = [new ColorRgba8(52, 60, 110), new ColorRgba8(40, 48, 88), new ColorRgba8(30, 38, 66)];

    private static readonly WebStyle s_brand = new(24, new(255, 255, 255)) { Family = WebFamily.Condensed, Weight = 800 };
    private static readonly WebStyle s_menu = new(15, new(186, 192, 212));
    private static readonly WebStyle s_heading = new(16, new(255, 255, 255)) { Weight = 700 };
    private static readonly WebStyle s_text = new(14, new(206, 210, 226)) { LineHeight = 1.45 };
    private static readonly WebStyle s_number = new(14, new(120, 220, 120)) { Family = WebFamily.Numbers, Weight = 600 };
    private static readonly WebStyle s_score = new(30, new(255, 255, 255)) { Family = WebFamily.Mono };
    private static readonly WebStyle s_button = new(14, new(20, 24, 30)) { Weight = 700 };

    private static readonly LinearGradient s_sky = new(new(0, 0), new(0, GameHeight), [new(0, new ColorRgba8(24, 26, 68)), new(0.6, new ColorRgba8(120, 70, 120)), new(1, new ColorRgba8(250, 150, 90))]) { Interpolation = ColorInterpolation.EncodedSrgb };
    private static readonly RadialGradient s_light = new(new(0, 0), 110, [new(0, new ColorRgba8(255, 190, 90, 130)), new(0.4, new ColorRgba8(255, 140, 50, 60)), new(1, new ColorRgba8(255, 120, 30, 0))]) { Interpolation = ColorInterpolation.EncodedSrgb };

    private readonly record struct Figure(PointF64 Place, double Speed, double Jump, int Kind, bool Turns);

    private readonly record struct Spark(PointF64 Place, PointF64 Speed, double Size, ColorRgba8 Color);

    private readonly Figure[] _figures = new Figure[FigureCount];
    private readonly Spark[] _sparks = new Spark[SparkCount];
    private readonly byte[] _tiles = new byte[ColumnCount * RowCount];
    private readonly TextLayout[] _digits = new TextLayout[10];
    private readonly GeometryPath[] _hills = new GeometryPath[3];
    private Bitmap _sheet = null!;
    private object _around = null!;
    private object _below = null!;

    public override string Name => "Web game";

    protected override void Load(WebPainter painter)
    {
        var (icons, random) = (SceneIcons.Create(24), new RandomNumbers(41));
        _sheet = SceneImages.CreateSprites(11);
        _around = painter.Record(() => DrawAround(painter, icons));
        _below = painter.Record(() => DrawBelow(painter));
        for (var i = 0; i < _digits.Length; i++)
        {
            _digits[i] = painter.CreateText(((char)('0' + i)).ToString(), s_score);
        }
        for (var i = 0; i < _hills.Length; i++)
        {
            // Two times the width of the canvas, and the second half is like the first one
            var hill = new PathBuilder().MoveTo(new(0, GameHeight)).LineTo(new(0, 260 + i * 60));
            for (var step = 0; step < 16; step++)
            {
                hill.QuadraticTo(new(step * 120 + 60, 260 + i * 60 - (step % 8 * 37 + i * 23) % 130), new(step * 120 + 120, 260 + i * 60));
            }
            _hills[i] = hill.LineTo(new(16 * 120, GameHeight)).Close().Build();
        }
        for (var column = 0; column < ColumnCount; column++)
        {
            // The ground has steps, and some tiles are in the air. 0 is no tile
            var ground = 5 + (column / 7 * 5 + column / 3) % 4;
            for (var row = 0; row < RowCount; row++)
            {
                _tiles[row * ColumnCount + column] = (byte)(row > ground ? 1 + (column * 3 + row * 5) % 14 : row == ground ? 17 + column % 8 : row == ground - 4 && column % 11 < 4 ? 26 : 0);
            }
        }
        for (var i = 0; i < _figures.Length; i++)
        {
            _figures[i] = new(new(random.Next(0, GameWidth), random.Next(120, 380)), random.Next(-2.5, 2.5), random.Next(4, 40), 32 + random.NextInt(220), i % 5 == 0);
        }
        for (var i = 0; i < _sparks.Length; i++)
        {
            _sparks[i] = new(new(random.Next(0, GameWidth), random.Next(0, GameHeight)), new(random.Next(-2, 2), random.Next(-3, -0.5)), random.Next(1, 5), new(255, (byte)random.Next(120, 240), 60, (byte)random.Next(90, 255)));
        }
    }

    public override void Draw(SceneCanvas canvas, SceneFrame frame)
    {
        var scroll = frame.Scroll / Scale;
        canvas.FillRect(new(0, 0, Width, Height), s_page, Matrix3x2F64.Identity);
        canvas.Draw(_around, At(0, -scroll));
        canvas.Draw(_below, At(GameLeft, GameTop + GameHeight + 24 - scroll));
        canvas.BeginClip(new(0, 0, GameWidth, GameHeight), 8, At(GameLeft, GameTop - scroll));
        DrawGame(canvas, frame.Index, GameTop - scroll);
        canvas.EndClip();
    }

    private void DrawGame(SceneCanvas canvas, int index, double top)
    {
        var place = At(GameLeft, top);
        canvas.FillRoundedRect(new(0, 0, GameWidth, GameHeight), 0, s_sky, place);
        for (var i = 0; i < _hills.Length; i++)
        {
            canvas.Fill(_hills[i], s_hills[i], At(GameLeft - index * (0.5 + i * 0.5) % 960, top));
        }

        // The ground moves to the left, and its first column comes back at the end
        var moved = index * 2.0 % (ColumnCount * TileSize);
        for (var column = 0; column < ColumnCount; column++)
        {
            var x = column * TileSize - moved;
            x = x < -TileSize ? x + ColumnCount * TileSize : x;
            for (var row = 0; row < RowCount; row++)
            {
                if (_tiles[row * ColumnCount + column] is var tile and > 0)
                {
                    DrawPicture(canvas, tile - 1, x, GameHeight - (RowCount - row) * TileSize, place);
                }
            }
        }
        for (var i = 0; i < _figures.Length; i++)
        {
            ref readonly var figure = ref _figures[i];
            var x = Wrap(figure.Place.X + figure.Speed * index, GameWidth + TileSize) - TileSize;
            var y = figure.Place.Y - figure.Jump * Math.Abs(Math.Sin(index * 0.08 + i));
            if (figure.Turns)
            {
                DrawPicture(canvas, figure.Kind, 0, 0, Around(new(GameLeft + x + 16, top + y + 16), 1, index * 0.1 + i, TileSize, TileSize));
            }
            else
            {
                DrawPicture(canvas, figure.Kind, x, y, place);
            }
        }
        for (var i = 0; i < _sparks.Length; i++)
        {
            ref readonly var spark = ref _sparks[i];
            var (x, y) = (Wrap(spark.Place.X + spark.Speed.X * index, GameWidth), Wrap(spark.Place.Y + spark.Speed.Y * index, GameHeight));
            canvas.FillRect(new(0, 0, spark.Size, spark.Size), spark.Color, At(GameLeft + x, top + y));
        }

        // Each light is added to what is below it, as with "lighter" in a canvas. Only a layer can do this today, so each one has its own.
        for (var i = 0; i < LightCount; i++)
        {
            var light = At(GameLeft + 60 + i * 96 + 30 * Math.Sin(index * 0.05 + i), top + 300 + 90 * Math.Cos(i * 2.1));
            canvas.BeginLayer(new(-110, -110, 110, 110), 1, BlendMode.Plus, light);
            canvas.FillRoundedRect(new(-110, -110, 110, 110), 0, s_light, light);
            canvas.EndLayer();
        }
        DrawDisplay(canvas, index, top);
    }

    private void DrawDisplay(SceneCanvas canvas, int index, double top)
    {
        var place = At(GameLeft + 16, top + 16);
        canvas.FillRoundedRect(new(0, 0, 300, 72), 8, s_display, place);
        var (score, digit) = (184_020 + index * 25, 6);
        while (--digit >= 0)
        {
            canvas.DrawText(_digits[score % 10], At(GameLeft + 30 + digit * 20, top + 22));
            score /= 10;
        }
        canvas.FillRoundedRect(new(14, 52, 286, 62), 5, s_line, place);
        canvas.FillRoundedRect(new(14, 52, 60 + 200 * (0.5 + 0.5 * Math.Cos(index * 0.03)), 62), 5, s_health, place);

        // The small map: the sheet of pictures stands for the world, with a point for each figure
        var map = At(GameLeft + GameWidth - 136, top + 16);
        canvas.BeginClip(new(0, 0, 120, 120), 60, map);
        canvas.FillRect(new(0, 0, 120, 120), s_display, map);
        canvas.DrawImage(_sheet, new(-20, -20, 140, 140), map);
        for (var i = 0; i < _figures.Length; i += 3)
        {
            canvas.FillEllipse(new(-2, -2, 2, 2), s_health, At(GameLeft + GameWidth - 136 + Wrap(_figures[i].Place.X + _figures[i].Speed * index, GameWidth) / 8, top + 16 + _figures[i].Place.Y / 5));
        }
        canvas.EndClip();
        canvas.StrokeRoundedRect(new(0, 0, 120, 120), 60, 2, s_white, map);
    }

    private void DrawPicture(SceneCanvas canvas, int kind, double x, double y, in Matrix3x2F64 matrix)
        => canvas.DrawSprite(_sheet, RectF64.FromSize(kind % 16 * 16, kind / 16 * 16, 16, 16), RectF64.FromSize(x, y, TileSize, TileSize), matrix);

    private static double Wrap(double value, double size) => value - Math.Floor(value / size) * size;

    private static void DrawAround(WebPainter painter, GeometryPath[] icons)
    {
        painter.FillBox(new(0, 0, ViewWidth, 64), 0, s_panel);
        painter.DrawIcon(icons[4], GameLeft, 18, 28, s_accent);
        painter.DrawText(GameLeft + 40, 15, "Pixelwood", s_brand);
        string[] items = ["Games", "New", "Friends", "Scores", "Help"];
        for (var i = 0; i < items.Length; i++)
        {
            painter.DrawText(360 + i * 92, 22, items[i], s_menu);
        }
        painter.DrawImage(SceneImages.CreateAvatar(5, 96), RectF64.FromSize(1388, 14, 36, 36), 18);
        painter.Canvas.DrawShadow(new(GameLeft, GameTop + 10, GameLeft + GameWidth, GameTop + GameHeight + 10), 8, 14, s_shadow, Matrix3x2F64.Identity);

        // The scores, and what the players write
        painter.DrawBox(new(1096, 96, 1424, 436), 8, s_panel, s_line);
        painter.DrawText(1112, 108, "Best of today", s_heading);
        for (var i = 0; i < 9; i++)
        {
            painter.DrawImage(SceneImages.CreateAvatar(i + 2, 48), RectF64.FromSize(1112, 142 + i * 32, 24, 24), 12);
            painter.DrawText(1146, 144 + i * 32, SceneText.CreateText(6000 + i, 2).TrimEnd('.'), s_text);
            painter.DrawText(1310, 144 + i * 32, (241_800 - i * 9_731).ToString("N0", CultureInfo.InvariantCulture), s_number, 98, 1, TextAlignment.End);
        }
        painter.DrawBox(new(1096, 452, 1424, 908), 8, s_panel, s_line);
        painter.DrawText(1112, 464, "Chat", s_heading);
        painter.Canvas.BeginClip(new(1097, 492, 1423, 850), 0, Matrix3x2F64.Identity);
        var y = 480.0;
        for (var i = 0; i < 12; i++)
        {
            y += painter.DrawText(1112, y, "*" + SceneText.CreateText(6100 + i, 1).TrimEnd('.') + "* " + SceneText.CreateText(6200 + i, 6 + i * 5 % 14), s_text, 296) + 8;
        }
        painter.Canvas.EndClip();
        painter.DrawBox(new(1112, 860, 1408, 896), 18, s_page, s_line);
        painter.DrawText(1130, 868, "Say something nice", s_menu);
    }

    private static void DrawBelow(WebPainter painter)
    {
        painter.DrawText(0, 0, "Pixelwood: the long evening", s_brand);
        painter.DrawButton(new(GameWidth - 150, 0, GameWidth, 40), 20, s_accent, "Full screen", s_button);
        painter.DrawText(0, 44, SceneText.CreateText(6300, 60), s_text, 720);
        painter.DrawText(0, 160, "Others play this too", s_heading);
        for (var i = 0; i < 12; i++)
        {
            var card = RectF64.FromSize(i % 4 * 244, 196 + i / 4 * 220, 228, 200);
            painter.DrawBox(card, 8, s_panel, s_line);
            painter.DrawImage(SceneImages.CreatePhoto(700 + i, 456, 256), new(card.Left, card.Top, card.Right, card.Top + 128), 8);
            painter.DrawText(card.Left + 12, card.Top + 138, SceneText.CreateText(6400 + i, 6), s_text, 204, 2);
        }
    }
}
