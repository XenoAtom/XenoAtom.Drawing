using System.Globalization;
using XenoAtom.Drawing;
using XenoAtom.Drawing.Text;

namespace Gallery.Pages;

/// <summary>An editor with a picture that is drawn by its code: colors for the syntax, a selection, a caret, a wavy line, a list to choose from, and a small map of the file.</summary>
internal sealed class CodeEditorPage : Page
{
    private const double LineHeight = 17;
    private const double CodeTop = 44;
    private const double CodeLeft = 172;

    private const string Code = """
        // Draws a sun that rises over the sea
        public static Picture CreateSunrise(double time)
        {
            var recorder = new PictureRecorder();
            var sky = new LinearGradient(new(0, 0), new(0, 270),
                Color.Parse("#2b1a63"), Color.Parse("#ff9a59"));
            recorder.FillRect(new RectF64(0, 0, 480, 270), sky);

            // Rays, which turn with the time
            PointF64 sun = new(240, 176);
            var ray = new Stroke(5) { Cap = LineCap.Round };
            for (var i = 0; i < 16; i++)
            {
                var angle = time + i * Math.Tau / 16;
                var end = 84 + i % 2 * 14;
                recorder.StrokeLine(GetPoint(sun, angle, 68),
                    GetPoint(sun, angle, end), ray, Colors.Gold);
            }
            recorder.FillEllipse(GetCircle(sun, 54), Colors.Gold);

            var sea = new RectF64(0, 176, 480, 270);
            recorder.FillRect(sea, water);
            recorder.FillRect(shine, Colors.Gold.With
            return recorder.Finish();
        }
        """;

    private static readonly Color s_ground = Color.Parse("#12162f");
    private static readonly Color s_panel = Color.Parse("#1a1f3f");
    private static readonly Color s_grid = Color.Parse("#2b3260");
    private static readonly Color s_highlight = Color.Parse("#1c2249");
    private static readonly Color s_text = Color.Parse("#d7dcf5");
    private static readonly Color s_muted = Color.Parse("#7480ab");
    private static readonly Color s_keyword = Color.Parse("#c08cff");
    private static readonly Color s_type = Color.Parse("#5fd7c9");
    private static readonly Color s_method = Color.Parse("#7fb2ff");
    private static readonly Color s_string = Color.Parse("#ffb27a");
    private static readonly Color s_number = Color.Parse("#ffd479");

    private readonly PictureRecorder _recorder = new();
    private readonly TextPen _pen;
    private readonly Picture _picture;

    public CodeEditorPage()
    {
        _pen = new TextPen(_recorder);
        _recorder.FillRect(new RectF64(0, 0, Width, Height), s_ground);
        DrawFiles(new RectF64(0, 0, 132, 480));
        DrawTabs(new RectF64(132, 0, Width, 32));
        DrawCode();
        DrawPreview(new RectF64(632, 44, 788, 132));
        DrawStatus(new RectF64(0, 480, Width, Height));
        _picture = _recorder.Finish();
        _pen.Dispose();
    }

    public override Color Background => s_ground;

    public override void Draw(PictureRecorder recorder, double seconds) => recorder.Draw(_picture);

    private void DrawFiles(RectF64 bounds)
    {
        _recorder.FillRect(bounds, s_panel);
        _pen.Write("SUNRISE", new TextStyle(Fonts.GetSans(9.5, 700), s_muted) { LetterSpacing = 1 }, 14, 11);
        (string Name, int Depth, Color Color)[] files =
        [
            ("Assets", 0, default), ("Pictures", 0, default), ("Boat.cs", 1, s_type), ("Clouds.cs", 1, s_type), ("Sunrise.cs", 1, s_type), ("Waves.cs", 1, s_type),
            ("Tests", 0, default), ("SunriseTests.cs", 1, s_type), ("Program.cs", 0, s_type), ("readme.md", 0, s_method), ("Sunrise.csproj", 0, s_string),
        ];
        for (var i = 0; i < files.Length; i++)
        {
            var (name, depth, color) = files[i];
            var top = 36 + i * 20;
            var left = 14 + depth * 12;
            if (i == 4)
            {
                _recorder.FillRoundedRect(new RoundedRectF64(new RectF64(6, top - 1, 126, top + 18), 5), Palette.Indigo.WithAlpha(0.4));
            }
            if (color.A == 0)
            {
                // A folder, which is open if it is not the first one
                _recorder.Stroke(i == 0 ? GeometryPath.Parse("M-2-3.5 2 0-2 3.5") : GeometryPath.Parse("M-3.5-2 0 2 3.5-2"), new Stroke(1.4) { Cap = LineCap.Round, Join = LineJoin.Round }, s_muted, Matrix3x2F64.CreateTranslation(left + 4, top + 9));
            }
            else
            {
                _recorder.FillRoundedRect(new RoundedRectF64(RectF64.FromSize(left, top + 4.5, 8, 9), 2), color);
            }
            _pen.Write(name, Fonts.GetSans(10.5, i == 4 ? 650 : 400), i == 4 ? Colors.White : s_text.WithAlpha(0.85), left + 14, top + 1.5);
            if (i == 3)
            {
                _recorder.FillEllipse(GetCircle(new(120, top + 9), 2.5), s_number);
            }
        }

        // What the file has
        _pen.Write("OUTLINE", new TextStyle(Fonts.GetSans(9.5, 700), s_muted) { LetterSpacing = 1 }, 14, 278);
        string[] members = ["CreateSunrise", "GetPoint", "GetCircle", "shine", "clouds"];
        for (var i = 0; i < members.Length; i++)
        {
            var isMethod = i < 3;
            DrawKind(new PointF64(18, 308 + i * 19), isMethod ? s_method : s_number, isMethod);
            _pen.Write(members[i], Fonts.GetSans(10.5), s_text.WithAlpha(0.85), 28, 300 + i * 19);
        }
    }

    /// <summary>Draws a box for a method, or a dot for a field.</summary>
    private void DrawKind(PointF64 center, Color color, bool isMethod)
    {
        if (isMethod)
        {
            _recorder.Stroke(GeometryPath.Parse("M0-5 4.5-2.5V2.5L0 5-4.5 2.5V-2.5ZM-4.5-2.5 0 0 4.5-2.5M0 0V5"), new Stroke(1.1) { Join = LineJoin.Round }, color, Matrix3x2F64.CreateTranslation(center.X, center.Y));
        }
        else
        {
            _recorder.StrokeEllipse(GetCircle(center, 3), new Stroke(1.8), color);
        }
    }

    private void DrawTabs(RectF64 bounds)
    {
        _recorder.FillRect(bounds, s_panel);
        string[] names = ["Program.cs", "Sunrise.cs", "Waves.cs"];
        for (var i = 0; i < names.Length; i++)
        {
            var tab = RectF64.FromSize(bounds.Left + i * 104, bounds.Top, 104, bounds.Height);
            if (i == 1)
            {
                _recorder.FillRect(tab, s_ground);
                _recorder.FillRect(RectF64.FromSize(tab.Left, 0, tab.Width, 2), Palette.Pink);
                _recorder.FillEllipse(GetCircle(new(tab.Right - 15, 16), 3), s_text);
            }
            _pen.Write(names[i], Fonts.GetSans(11, i == 1 ? 600 : 400), i == 1 ? Colors.White : s_muted, tab.Left + 14, 8);
        }

        // Run
        _recorder.Fill(GeometryPath.Parse("M-4-5.5 6 0-4 5.5Z"), Color.Parse("#4fd18b"), Matrix3x2F64.CreateTranslation(776, 16));
    }

    private void DrawCode()
    {
        // Each word has the color of what it is. All of it is one text, so that the layout knows the place of each character
        using var builder = new TextLayoutBuilder(Fonts.Fallback);
        var font = Fonts.GetMono(10.5);
        AppendCode(builder, font);
        var layout = builder.Build(new TextLayoutOptions { LineHeight = LineHeight });
        var place = Matrix3x2F64.CreateTranslation(CodeLeft, CodeTop);

        // The lines that git calls new, and the line with the caret
        const int CaretLine = 22;
        _recorder.FillRoundedRect(new RoundedRectF64(RectF64.FromSize(138, CodeTop + 8 * LineHeight, 3, 11 * LineHeight), 1.5), Color.Parse("#4fd18b"));
        _recorder.FillRoundedRect(new RoundedRectF64(RectF64.FromSize(138, CodeTop + CaretLine * LineHeight, 3, LineHeight), 1.5), s_number);
        _recorder.FillRect(RectF64.FromSize(144, CodeTop + CaretLine * LineHeight, 412, LineHeight), s_highlight);
        for (var i = 0; i < layout.Lines.Length; i++)
        {
            _pen.Write(string.Create(CultureInfo.InvariantCulture, $"{i + 12}"), font, i == CaretLine ? s_text : s_muted.WithAlpha(0.7), 162, CodeTop + layout.Lines[i].Top + 1.4, 1);
        }

        // How deep the code is
        for (var line = 2; line < 24; line++)
        {
            var depth = line is >= 12 and <= 16 ? 2 : line is 2 ? 0 : 1;
            for (var i = 0; i < depth; i++)
            {
                _recorder.FillRect(RectF64.FromSize(CodeLeft + 1 + i * 25.2, CodeTop + line * LineHeight, 1, LineHeight), s_grid);
            }
        }

        // A selection: three lines, with rounded corners
        var start = Code.IndexOf("angle = time", StringComparison.Ordinal);
        foreach (var part in layout.GetSelection(new TextRange(start, Code.IndexOf("end), ray", StringComparison.Ordinal) + 4)))
        {
            _recorder.FillRoundedRect(new RoundedRectF64(part, 2.5), Palette.Indigo.WithAlpha(0.45), place);
        }
        layout.Draw(_recorder, place);

        // The program does not know this name yet
        var unknown = Code.IndexOf("water", StringComparison.Ordinal);
        DrawWave(layout.GetSelection(new TextRange(unknown, unknown + 5))[0], Color.Parse("#ff5d73"), place);

        var caret = layout.GetCaret(new TextPosition(Code.IndexOf("Gold.With", StringComparison.Ordinal) + 9), 1.6);
        _recorder.FillRect(caret, Colors.White, place);
        DrawMap(new RectF64(590, CodeTop, 624, 476));
        DrawChoices(new PointF64(CodeLeft + caret.Left - 34, CodeTop + caret.Top));
    }

    /// <summary>Appends the code with a color for each word.</summary>
    private static void AppendCode(TextLayoutBuilder builder, Font font)
    {
        string[] keywords = ["public", "static", "var", "new", "for", "return", "double"];
        for (var i = 0; i < Code.Length;)
        {
            var end = i + 1;
            var color = s_text;
            if (Code[i] == '/' && Code[end] == '/')
            {
                end = Code.IndexOf('\n', i);
                color = s_muted;
            }
            else if (Code[i] == '"')
            {
                end = Code.IndexOf('"', end) + 1;
                color = s_string;
            }
            else if (char.IsLetterOrDigit(Code[i]))
            {
                while (end < Code.Length && char.IsLetterOrDigit(Code[end]))
                {
                    end++;
                }
                color = char.IsDigit(Code[i]) ? s_number
                    : keywords.Contains(Code[i..end]) ? s_keyword
                    : !char.IsUpper(Code[i]) ? s_text
                    : end < Code.Length && Code[end] == '(' && !Code.AsSpan(0, i).EndsWith("new ") ? s_method : s_type;
            }
            builder.Append(Code.AsSpan(i, end - i), new TextStyle(font, color));
            i = end;
        }
    }

    private void DrawWave(RectF64 word, Color color, in Matrix3x2F64 place)
    {
        var path = new PathBuilder().MoveTo(new(word.Left, word.Bottom - 2));
        for (var x = word.Left; x < word.Right - 1; x += 4)
        {
            path.QuadraticTo(new(x + 1, word.Bottom - 4.5), new(x + 2, word.Bottom - 2)).QuadraticTo(new(x + 3, word.Bottom + 0.5), new(x + 4, word.Bottom - 2));
        }
        _recorder.Stroke(path.Build(), new Stroke(1.1), color, place);
    }

    /// <summary>Draws the file so small that a word is only a line.</summary>
    private void DrawMap(RectF64 bounds)
    {
        _recorder.FillRoundedRect(new RoundedRectF64(new RectF64(bounds.Left - 3, bounds.Top + 32, bounds.Right + 3, bounds.Top + 106), 3), s_grid.WithAlpha(0.8));
        var random = new Random(4);
        Color[] colors = [s_text, s_text, s_keyword, s_type, s_method, s_number];
        for (var line = 0; line < 138; line++)
        {
            var depth = 1 + Math.Abs(line * 7 % 23 - 11) / 4;
            if (line % 11 == 7)
            {
                continue;
            }
            var x = bounds.Left + depth * 2.2;
            var words = line % 11 == 8 ? 1 : 2 + random.Next(4);
            for (var word = 0; word < words && x < bounds.Right - 3; word++)
            {
                var width = Math.Min(2 + random.Next(7), bounds.Right - x);
                _recorder.FillRect(RectF64.FromSize(x, bounds.Top + line * 3, width, 1.4), (line % 11 == 8 ? s_muted : colors[random.Next(colors.Length)]).WithAlpha(0.6));
                x += width + 1.5;
            }
        }
        _recorder.FillRect(RectF64.FromSize(bounds.Left - 3, bounds.Top + 94, 40, 1.5), Color.Parse("#ff5d73"));
    }

    private void DrawChoices(PointF64 place)
    {
        // Above the caret, because there is no room below it
        var bounds = RectF64.FromSize(place.X, place.Y - 88, 166, 84);
        var card = new RoundedRectF64(bounds, 7);
        _recorder.DrawShadow(card, new Shadow { Color = Colors.Black.WithAlpha(0.55), Offset = new SizeF64(0, 8), Blur = 24 });
        _recorder.FillRoundedRect(card, Color.Parse("#262d57"));
        _recorder.StrokeRoundedRect(card.Deflate(0.5), new Stroke(1), Color.Parse("#465089"));
        (string Match, string Ending, string Type)[] choices = [("With", "Alpha", "Color"), ("", "ToLinear", "Vector4"), ("", "ToOklch", "tuple"), ("", "ToString", "string")];
        for (var i = 0; i < choices.Length; i++)
        {
            var top = bounds.Top + 4 + i * 19;
            if (i == 0)
            {
                _recorder.FillRoundedRect(new RoundedRectF64(new RectF64(bounds.Left + 4, top, bounds.Right - 4, top + 19), 5), Palette.Indigo);
            }
            DrawKind(new PointF64(bounds.Left + 15, top + 9.5), i == 0 ? Colors.White : s_method, isMethod: true);
            var match = _pen.Write(choices[i].Match, new TextStyle(Fonts.GetMono(10.5), s_number), bounds.Left + 26, top + 2);
            _pen.Write(choices[i].Ending, Fonts.GetMono(10.5), Colors.White, bounds.Left + 26 + match.Width, top + 2);
            _pen.Write(choices[i].Type, Fonts.GetSans(10), i == 0 ? Colors.White : s_muted, bounds.Right - 12, top + 2.5, 1);
        }
    }

    /// <summary>Draws what the code draws.</summary>
    private void DrawPreview(RectF64 bounds)
    {
        var sun = new PointF64(240, 176);
        var place = Matrix3x2F64.CreateFromRects(new RectF64(0, 0, 480, 270), bounds);
        using (_recorder.Clip(new RoundedRectF64(bounds, 7)))
        {
            _recorder.FillRect(new RectF64(0, 0, 480, 270), new LinearGradient(new(0, 0), new(0, 270), Color.Parse("#2b1a63"), Color.Parse("#ff9a59")), place);
            for (var i = 0; i < 16; i++)
            {
                _recorder.StrokeLine(GetPoint(sun, i * Math.Tau / 16, 68), GetPoint(sun, i * Math.Tau / 16, 84 + i % 2 * 14), new Stroke(5) { Cap = LineCap.Round }, Colors.Gold, place);
            }
            _recorder.FillEllipse(GetCircle(sun, 54), Colors.Gold, place);
            _recorder.FillRect(new RectF64(0, 176, 480, 270), Color.Parse("#0f7f95"), place);
            for (var i = 0; i < 6; i++)
            {
                _recorder.FillRoundedRect(new RoundedRectF64(RectF64.FromSize(240 - 52 + i * 7, 186 + i * 13, 104 - i * 14, 5), 2.5), Colors.Gold.WithAlpha(0.8 - i * 0.1), place);
            }
        }
        _recorder.StrokeRoundedRect(new RoundedRectF64(bounds, 7).Deflate(0.5), new Stroke(1), Color.Parse("#465089"));
        _pen.Write("Preview", Fonts.GetSans(10.5, 600), s_text, bounds.Left, bounds.Bottom + 7);
        _pen.Write("time = 0", Fonts.GetMono(9.5), s_muted, bounds.Right, bounds.Bottom + 8, 1);
        _recorder.FillRoundedRect(new RoundedRectF64(new RectF64(bounds.Left, bounds.Bottom + 28, bounds.Right, bounds.Bottom + 31), 1.5), s_grid);
        _recorder.FillEllipse(GetCircle(new(bounds.Left + 5, bounds.Bottom + 29.5), 5), Palette.Pink);

        // The problems of the file, and the time of its frames
        var top = bounds.Bottom + 56;
        _pen.Write("PROBLEMS", new TextStyle(Fonts.GetSans(9.5, 700), s_muted) { LetterSpacing = 1 }, bounds.Left, top);
        _recorder.FillEllipse(GetCircle(new(bounds.Left + 5, top + 30), 5), Color.Parse("#ff5d73"));
        _recorder.Stroke(GeometryPath.Parse("M-2-2 2 2M2-2-2 2"), new Stroke(1.3) { Cap = LineCap.Round }, Colors.White, Matrix3x2F64.CreateTranslation(bounds.Left + 5, top + 30));
        _pen.Write("water does not exist", Fonts.GetSans(10.5), s_text, bounds.Left + 17, top + 22);
        _pen.Write("Sunrise.cs, line 33", Fonts.GetSans(9.5), s_muted, bounds.Left + 17, top + 37);

        _pen.Write("FRAMES", new TextStyle(Fonts.GetSans(9.5, 700), s_muted) { LetterSpacing = 1 }, bounds.Left, top + 72);
        var line = new PathBuilder();
        for (var i = 0; i <= 38; i++)
        {
            var y = top + 142 - 11 * (1.4 + Math.Sin(i * 0.9) * 0.4 + Math.Sin(i * 2.3) * 0.5 + (i == 24 ? 2.4 : 0));
            _ = i == 0 ? line.MoveTo(new(bounds.Left, y)) : line.LineTo(new(bounds.Left + i * bounds.Width / 38, y));
        }
        var curve = line.Build();
        _recorder.Fill(line.LineTo(new(bounds.Right, top + 150)).LineTo(new(bounds.Left, top + 150)).Close().Build(), new LinearGradient(new(0, top + 94), new(0, top + 150), s_type.WithAlpha(0.4), s_type.WithAlpha(0)));
        _recorder.Stroke(curve, new Stroke(1.5) { Join = LineJoin.Round }, s_type);
        _pen.Write("0.21 ms", Fonts.GetSans(10.5, 650), s_text, bounds.Left, top + 156);
        _pen.Write("0 bytes", Fonts.GetSans(10.5), s_muted, bounds.Right, top + 156, 1);

        _pen.Write("COLORS", new TextStyle(Fonts.GetSans(9.5, 700), s_muted) { LetterSpacing = 1 }, bounds.Left, top + 192);
        Color[] colors = [Color.Parse("#2b1a63"), Color.Parse("#ff9a59"), Colors.Gold, Color.Parse("#0f7f95")];
        for (var i = 0; i < colors.Length; i++)
        {
            _recorder.FillRoundedRect(new RoundedRectF64(RectF64.FromSize(bounds.Left + i * 40, top + 214, 36, 26), 6), colors[i]);
        }
    }

    private void DrawStatus(RectF64 bounds)
    {
        _recorder.FillRect(bounds, Palette.Indigo);
        _recorder.Stroke(GeometryPath.Parse("M0-4V4M0 1C6 1 7-1 7-4"), new Stroke(1.4), Colors.White, Matrix3x2F64.CreateTranslation(17, 490));
        foreach (var (x, y) in (ReadOnlySpan<(double, double)>)[(17, 485), (17, 495), (24, 485)])
        {
            _recorder.FillEllipse(GetCircle(new(x, y), 2), Colors.White);
        }
        _pen.Write("add/sunrise", Fonts.GetSans(10.5), Colors.White, 32, 482.5);
        _pen.Write("1 problem", Fonts.GetSans(10.5), Colors.White, 110, 482.5);
        _pen.Write("Line 34, column 46", Fonts.GetSans(10.5), Colors.White, 700, 482.5, 1);
        _pen.Write("C#", Fonts.GetSans(10.5, 650), Colors.White, 788, 482.5, 1);
    }

    private static PointF64 GetPoint(PointF64 center, double angle, double distance) => new(center.X + Math.Cos(angle) * distance, center.Y + Math.Sin(angle) * distance);
}
