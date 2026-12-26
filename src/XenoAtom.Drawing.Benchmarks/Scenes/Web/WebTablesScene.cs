using System.Globalization;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Text;

namespace XenoAtom.Drawing.Benchmarks.Scenes.Web;

/// <summary>
/// A program in the browser: a dark column with a menu, four cards with charts, and a table with 100 rows of 12 cells. Each cell has a clip for text that is too long, in the
/// clip of the list, in the clip of the card. Only the table scrolls. While it moves, the charts go on, a ring turns, rows light up that got new values, and gray bars shine
/// where the content is still missing.
/// </summary>
internal sealed class WebTablesScene : WebScene
{
    private const int RowCount = 100;
    private const double RowHeight = 32;
    private const double CardWidth = 300;
    private const double CardHeight = 128;
    private const double ChartWidth = 268;
    private const double ChartHeight = 44;

    // The size of the table, and the part of it for the rows.
    private const double TableTop = 236;
    private const double TableWidth = 1248;
    private const double TableHeight = 764;
    private const double RowsTop = 88;

    private static readonly SceneColor s_page = new ColorRgba8(241, 243, 247);
    private static readonly SceneColor s_white = new ColorRgba8(255, 255, 255);
    private static readonly SceneColor s_line = new ColorRgba8(228, 231, 237);
    private static readonly SceneColor s_head = new ColorRgba8(248, 249, 251);
    private static readonly SceneColor s_side = new ColorRgba8(22, 27, 40);
    private static readonly SceneColor s_active = new ColorRgba8(52, 62, 92);
    private static readonly SceneColor s_icon = new ColorRgba8(138, 148, 172);
    private static readonly SceneColor s_accent = new ColorRgba8(74, 92, 232);
    private static readonly SceneColor s_shadow = new ColorRgba8(20, 28, 50, 30);

    private static readonly WebStyle s_brand = new(20, new(255, 255, 255)) { Weight = 700 };
    private static readonly WebStyle s_menu = new(14, new(196, 204, 222)) { Weight = 500 };
    private static readonly WebStyle s_title = new(20, new(28, 34, 48)) { Weight = 700 };
    private static readonly WebStyle s_label = new(13, new(104, 112, 130)) { Weight = 500 };
    private static readonly WebStyle s_value = new(28, new(28, 34, 48)) { Family = WebFamily.Numbers, Weight = 700 };
    private static readonly WebStyle s_columnTitle = new(12, new(104, 112, 130)) { Weight = 600 };
    private static readonly WebStyle s_cell = new(13, new(44, 50, 66));
    private static readonly WebStyle s_number = new(13, new(44, 50, 66)) { Family = WebFamily.Numbers };
    private static readonly WebStyle s_code = new(12, new(104, 112, 130)) { Family = WebFamily.Mono };
    private static readonly WebStyle s_button = new(13, new(255, 255, 255)) { Weight = 600 };

    private static readonly (string Name, SceneColor Back, WebStyle Style)[] s_states =
    [
        ("Paid", new ColorRgba8(222, 245, 230), new(11, new(20, 110, 60)) { Weight = 600 }), ("Open", new ColorRgba8(255, 240, 212), new(11, new(146, 88, 0)) { Weight = 600 }),
        ("Late", new ColorRgba8(254, 226, 228), new(11, new(170, 24, 40)) { Weight = 600 }), ("Draft", new ColorRgba8(232, 235, 242), new(11, new(80, 88, 106)) { Weight = 600 }),
    ];

    private static readonly SceneColor[] s_chartColors = [new ColorRgba8(74, 92, 232), new ColorRgba8(18, 150, 120), new ColorRgba8(226, 110, 40), new ColorRgba8(170, 70, 200)];
    private static readonly (string Title, double Width, bool IsNumber)[] s_columns =
        [("", 40, false), ("Number", 88, false), ("Customer", 196, false), ("City", 104, false), ("Project", 202, false), ("State", 84, false), ("Progress", 112, false), ("Hours", 68, true), ("Rate", 68, true), ("Total", 96, true), ("Due", 106, false), ("", 84, false)];

    // Light that runs over gray bars while the content is missing. The bars are a clip, and the box with the gradient moves, so that no frame needs a new gradient.
    private static readonly LinearGradient s_shine = new(new(0, 0), new(200, 0), [new(0, new ColorRgba8(255, 255, 255, 0)), new(0.5, new ColorRgba8(255, 255, 255, 190)), new(1, new ColorRgba8(255, 255, 255, 0))]) { Interpolation = ColorInterpolation.EncodedSrgb };
    private static readonly GeometryPath s_arc = new PathBuilder().ArcAround(new(10, 10), 8, 0, 1.6 * Math.PI).Build();

    private object _frame = null!;
    private object _tableHead = null!;
    private readonly object[] _cards = new object[4];
    private readonly (GeometryPath Line, GeometryPath Area, Gradient Paint)[] _charts = new (GeometryPath, GeometryPath, Gradient)[4];
    private readonly object[] _rows = new object[RowCount];
    private GeometryPath _bones = null!;

    public override string Name => "Web tables";

    protected override void Load(WebPainter painter)
    {
        var icons = SceneIcons.Create(24);
        var random = new RandomNumbers(19);
        _frame = painter.Record(() => DrawFrame(painter, icons));
        _tableHead = painter.Record(() => DrawTableHead(painter, icons));
        for (var i = 0; i < _cards.Length; i++)
        {
            _cards[i] = painter.Record(() => DrawCard(painter, i));
            _charts[i] = CreateChart(random, s_chartColors[i].Srgb);
        }
        for (var i = 0; i < _rows.Length; i++)
        {
            _rows[i] = painter.Record(() => DrawRow(painter, icons, random, i));
        }
        var bones = new PathBuilder();
        for (var i = 0; i < 6; i++)
        {
            bones.AddRoundedRect(new(RectF64.FromSize(0, i * 28, 40, 16), 8)).AddRoundedRect(new(RectF64.FromSize(52, i * 28, 132 - i * 37 % 60, 16), 8));
        }
        _bones = bones.Build();
    }

    public override void Draw(SceneCanvas canvas, SceneFrame frame)
    {
        canvas.FillRect(new(0, 0, Width, Height), s_page, Matrix3x2F64.Identity);
        canvas.Draw(_frame, At(0, 0));
        for (var i = 0; i < _cards.Length; i++)
        {
            var (left, top) = (264 + i * (CardWidth + 16), 88.0);
            canvas.Draw(_cards[i], At(left, top));

            // The line is longer than the card, and moves by one of its points in four frames. An engine that gets new values makes a new path each time.
            var (line, area, paint) = _charts[i];
            var moved = left + 16 - frame.Index % 160 * (ChartWidth / 40 / 4);
            canvas.BeginClip(new(0, 0, ChartWidth, ChartHeight + 2), 0, At(left + 16, top + 72));
            canvas.Fill(area, paint, At(moved, top + 72));
            canvas.Stroke(line, 2, s_chartColors[i], At(moved, top + 72));
            canvas.EndClip();
        }
        DrawTable(canvas, frame);

        // In the column at the left: what is still missing, and the ring that turns.
        canvas.Fill(_bones, s_active, At(24, 716));
        canvas.BeginClip(_bones, At(24, 716));
        canvas.FillRoundedRect(new(0, 0, 200, 160), 0, s_shine, At(24 - 200 + 400 * GetProgress(frame.Index + 24, 48), 716));
        canvas.EndClip();
        canvas.Stroke(s_arc, 2.5, s_accent, Around(new(1300, 32), 1, frame.Index * 0.15, 20, 20));
    }

    private void DrawTable(SceneCanvas canvas, SceneFrame frame)
    {
        var place = At(264, TableTop);
        canvas.DrawShadow(new(0, 2, TableWidth, TableHeight + 2), 10, 4, s_shadow, place);
        canvas.FillRoundedRect(new(0, 0, TableWidth, TableHeight), 10, s_white, place);
        canvas.BeginClip(new(0, 0, TableWidth, TableHeight), 10, place);
        canvas.BeginClip(new(0, RowsTop, TableWidth, TableHeight), 0, place);
        var scroll = 60 + frame.Scroll / Scale;
        for (var i = 0; i < _rows.Length; i++)
        {
            canvas.Draw(_rows[i], At(264, TableTop + RowsTop + i * RowHeight - scroll));
        }

        // Three rows got new values, and their light fades out.
        for (var i = 0; i < 3 && frame.Index > 0; i++)
        {
            var (row, age) = (4 + (frame.Index / 30 * 7 + i * 5) % 18, frame.Index % 30 / 30.0);
            var light = new ColorRgba8(255, 214, 90, (byte)(110 * (1 - age)));
            canvas.FillRect(new(0, 0, TableWidth, RowHeight - 1), light, At(264, TableTop + RowsTop + row * RowHeight - scroll));
        }
        canvas.EndClip();
        canvas.Draw(_tableHead, place);

        // The bar beside the rows
        var height = (TableHeight - RowsTop) * (TableHeight - RowsTop) / (RowCount * RowHeight);
        canvas.FillRoundedRect(RectF64.FromSize(TableWidth - 10, RowsTop + scroll * (TableHeight - RowsTop) / (RowCount * RowHeight), 6, height), 3, s_icon, place);
        canvas.EndClip();
    }

    private static void DrawFrame(WebPainter painter, GeometryPath[] icons)
    {
        painter.FillBox(new(0, 0, 240, ViewHeight), 0, s_side);
        painter.DrawIcon(icons[0], 24, 20, 26, s_accent);
        painter.DrawText(60, 19, "Ledgerline", s_brand);
        string[] items = ["Overview", "Customers", "Invoices", "Projects", "Hours", "Reports", "Budgets", "Team", "Files", "Calendar", "Messages", "Rules", "Import", "Settings"];
        for (var i = 0; i < items.Length; i++)
        {
            if (i == 2)
            {
                painter.FillBox(RectF64.FromSize(12, 78 + i * 40, 216, 36), 8, s_active);
            }
            painter.DrawIcon(icons[i], 26, 87 + i * 40, 18, i == 2 ? s_white : s_icon);
            painter.DrawText(58, 86 + i * 40, items[i], s_menu);
            if (i % 5 == 1)
            {
                painter.DrawButton(RectF64.FromSize(190, 87 + i * 40, 28, 18), 9, s_accent, (i * 3 + 2).ToString(CultureInfo.InvariantCulture), s_button);
            }
        }
        painter.DrawText(24, 676, "Loading your team", s_menu);
        painter.DrawImage(SceneImages.CreateAvatar(1, 72), RectF64.FromSize(24, 964, 36, 36), 18);
        painter.DrawText(72, 962, "*Ada Brun*", s_menu);
        painter.DrawText(72, 982, "Accounting", s_columnTitle);

        painter.FillBox(new(240, 0, ViewWidth, 64), 0, s_white);
        painter.FillBox(new(240, 63, ViewWidth, 64), 0, s_line);
        painter.DrawText(264, 18, "Invoices", s_title);
        painter.DrawBox(new(520, 14, 900, 50), 8, s_head, s_line);
        painter.DrawIcon(icons[6], 532, 24, 16, s_icon);
        painter.DrawText(558, 23, "Find an invoice, a customer or a project", s_label);
        painter.DrawText(1322, 23, "Saving", s_label);
        painter.DrawButton(new(1392, 14, 1512, 50), 8, s_accent, "New invoice", s_button);
    }

    private static void DrawCard(WebPainter painter, int index)
    {
        painter.Canvas.DrawShadow(new(0, 2, CardWidth, CardHeight + 2), 10, 4, s_shadow, Matrix3x2F64.Identity);
        painter.DrawBox(new(0, 0, CardWidth, CardHeight), 10, s_white, s_line);
        string[] titles = ["Paid this month", "Hours", "Open invoices", "Days until paid"], values = ["48,210", "1,204", "37", "18.4"], changes = ["+12 %", "+3 %", "-8 %", "-2 %"];
        painter.DrawText(16, 12, titles[index], s_label);
        painter.DrawText(16, 32, values[index], s_value);
        painter.DrawButton(new(CardWidth - 72, 14, CardWidth - 16, 34), 10, s_states[index / 2 * 2].Back, changes[index], s_states[index / 2 * 2].Style);
    }

    private static (GeometryPath Line, GeometryPath Area, Gradient Paint) CreateChart(RandomNumbers random, ColorRgba8 color)
    {
        var points = new PointF64[81];
        var value = 22.0;
        for (var i = 0; i < points.Length; i++)
        {
            value = Math.Clamp(value + random.Next(-9, 9), 4, ChartHeight - 4);
            points[i] = new(i * ChartWidth / 40, value);
        }
        var area = new PathBuilder().MoveTo(new(0, ChartHeight + 2)).LinesTo(points).LineTo(new(points[^1].X, ChartHeight + 2)).Close().Build();
        var paint = new LinearGradient(new(0, 0), new(0, ChartHeight), new ColorRgba8(color.R, color.G, color.B, 90), new ColorRgba8(color.R, color.G, color.B, 0)) { Interpolation = ColorInterpolation.EncodedSrgb };
        return (new PathBuilder().MoveTo(points[0]).LinesTo(points.AsSpan(1)).Build(), area, paint);
    }

    private static void DrawTableHead(WebPainter painter, GeometryPath[] icons)
    {
        painter.DrawText(20, 14, "All invoices", s_title);
        painter.DrawText(150, 20, "2,418 rows · 100 on this page", s_label);
        string[] buttons = ["Filter", "Sort", "Group", "Export"];
        for (var i = 0; i < buttons.Length; i++)
        {
            painter.DrawBox(RectF64.FromSize(TableWidth - 400 + i * 98, 12, 88, 32), 6, s_white, s_line);
            painter.DrawIcon(icons[i + 7], TableWidth - 392 + i * 98, 20, 16, s_icon);
            painter.DrawText(TableWidth - 370 + i * 98, 20, buttons[i], s_columnTitle);
        }
        painter.FillBox(new(0, 56, TableWidth, RowsTop), 0, s_head);
        painter.FillBox(new(0, RowsTop - 1, TableWidth, RowsTop), 0, s_line);
        var x = 0.0;
        foreach (var (title, width, isNumber) in s_columns)
        {
            painter.DrawText(x + 12, 64, title, s_columnTitle, width - 24, 1, isNumber ? TextAlignment.End : TextAlignment.Start);
            x += width;
        }
    }

    private static void DrawRow(WebPainter painter, GeometryPath[] icons, RandomNumbers random, int index)
    {
        painter.FillBox(new(0, 0, TableWidth, RowHeight), 0, index % 2 == 0 ? s_white : s_head);
        painter.FillBox(new(0, RowHeight - 1, TableWidth, RowHeight), 0, s_line);
        var culture = CultureInfo.InvariantCulture;
        var (x, hours, rate) = (0.0, 4 + random.NextInt(1600) / 10.0, 60 + random.NextInt(9) * 5);
        for (var column = 0; column < s_columns.Length; column++)
        {
            var width = s_columns[column].Width;
            painter.Canvas.BeginClip(new(x, 0, x + width, RowHeight), 0, Matrix3x2F64.Identity);
            switch (column)
            {
                case 0:
                    var isChecked = index % 6 == 2;
                    painter.DrawBox(RectF64.FromSize(x + 12, 8, 16, 16), 4, isChecked ? s_accent : s_white, isChecked ? s_accent : s_icon);
                    break;
                case 1:
                    painter.DrawText(x + 12, 7, string.Create(culture, $"R-{24180 - index}"), s_code);
                    break;
                case 2:
                    painter.DrawImage(SceneImages.CreateAvatar(index % 24, 48), RectF64.FromSize(x + 12, 5, 22, 22), 11);
                    painter.DrawText(x + 42, 7, "*" + SceneText.CreateText(2000 + index, 2).TrimEnd('.') + "*", s_cell);
                    break;
                case 5:
                    var (name, back, style) = s_states[random.NextInt(s_states.Length)];
                    painter.DrawButton(RectF64.FromSize(x + 12, 7, 48, 18), 9, back, name, style);
                    break;
                case 6:
                    painter.FillBox(new(x + 12, 13, x + width - 12, 19), 3, s_line);
                    painter.FillBox(RectF64.FromSize(x + 12, 13, 8 + random.NextInt((int)width - 32), 6), 3, s_chartColors[index % 4]);
                    break;
                case 7 or 8 or 9:
                    var number = column switch { 7 => hours, 8 => rate, _ => hours * rate };
                    painter.DrawText(x + 12, 7, number.ToString(column == 8 ? "N0" : "N1", culture), s_number, width - 24, 1, TextAlignment.End);
                    break;
                case 10:
                    painter.DrawText(x + 12, 7, string.Create(culture, $"2026-{1 + index % 12:00}-{1 + index * 7 % 28:00}"), s_number);
                    break;
                case 11:
                    for (var i = 0; i < 3; i++)
                    {
                        painter.DrawIcon(icons[i * 4 + 3], x + 10 + i * 22, 8, 16, s_icon);
                    }
                    break;
                default:
                    // Longer than the cell now and then, so the clip cuts it
                    painter.DrawText(x + 12, 7, SceneText.CreateText(3000 + index * 12 + column, column == 3 ? 1 : 5).TrimEnd('.'), s_cell);
                    break;
            }
            painter.Canvas.EndClip();
            x += width;
        }
    }
}
