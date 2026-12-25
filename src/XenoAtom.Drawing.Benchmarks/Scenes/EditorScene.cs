using System.Globalization;
using XenoAtom.Drawing.Text;

namespace XenoAtom.Drawing.Benchmarks.Scenes;

/// <summary>An editor for code on a screen with a scale of 2: two files side by side with colors for the syntax, and a list of files.</summary>
internal sealed class EditorScene : Scene
{
    private const int LineCount = 400;
    private const int LineHeight = 40;
    private const int TreeWidth = 480;

    private static readonly SceneColor s_background = new ColorRgba8(30, 30, 30);
    private static readonly SceneColor s_side = new ColorRgba8(37, 37, 38);
    private static readonly SceneColor s_selection = new ColorRgba8(38, 79, 120);
    private static readonly SceneColor s_plain = new ColorRgba8(212, 212, 212);
    private static readonly SceneColor s_comment = new ColorRgba8(106, 153, 85);
    private static readonly SceneColor s_keyword = new ColorRgba8(86, 156, 214);
    private static readonly SceneColor s_type = new ColorRgba8(78, 201, 176);
    private static readonly SceneColor s_string = new ColorRgba8(206, 145, 120);
    private static readonly SceneColor s_number = new ColorRgba8(181, 206, 168);
    private static readonly SceneColor s_lineNumber = new ColorRgba8(133, 133, 133);
    private static readonly SceneColor[] s_colors = [s_plain, s_comment, s_keyword, s_type, s_string, s_number, s_lineNumber];

    private static readonly HashSet<string> s_keywords =
        ["internal", "sealed", "class", "int", "public", "const", "private", "readonly", "new", "void", "bool", "if", "throw", "nameof", "for", "var", "foreach", "ref", "in", "static", "is"];

    private object[] _lines = [];
    private object _tree = null!;

    public override string Name => "Editor";

    public override void Load(SceneCanvas canvas)
    {
        using var builder = new TextLayoutBuilder(FontCollection.Empty);
        var style = new TextStyle(new Font(SceneText.Mono.Face, 26));
        _lines = new object[LineCount];
        for (var i = 0; i < LineCount; i++)
        {
            var number = (i + 1).ToString(CultureInfo.InvariantCulture).PadLeft(4);
            builder.Clear().Append(number + "   ", style with { Color = s_lineNumber.Color });
            AddCode(builder, SceneText.Code[i % SceneText.Code.Length], style);
            var layout = builder.Build();
            _lines[i] = canvas.CreatePicture(canvas => SceneText.Draw(canvas, layout, SceneText.Mono, GetColor, Matrix3x2F64.Identity));
        }

        var treeStyle = new TextStyle(new Font(SceneText.Regular.Face, 26), s_plain.Color);
        _tree = canvas.CreatePicture(canvas =>
        {
            for (var i = 0; i < Height / 44; i++)
            {
                var layout = builder.Clear().Append(SceneText.CreateText(i, 2 + i % 3).Replace(' ', '_') + "cs", treeStyle).Build();
                SceneText.Draw(canvas, layout, SceneText.Regular, GetColor, Matrix3x2F64.CreateTranslation(30 + i % 4 * 24, i * 44 + 4));
            }
        });
    }

    public override void Draw(SceneCanvas canvas, SceneFrame frame)
    {
        var none = Matrix3x2F64.Identity;
        canvas.FillRect(new(0, 0, Width, Height), s_background, none);
        canvas.FillRect(new(0, 0, TreeWidth, Height), s_side, none);
        canvas.Draw(_tree, none);
        const int width = (Width - TreeWidth) / 2;
        for (var pane = 0; pane < 2; pane++)
        {
            double left = TreeWidth + pane * width;
            canvas.BeginClip(new(left, 0, left + width - 4, Height), 0);
            canvas.FillRect(new(left + 180, 10 * LineHeight, left + 900, 13 * LineHeight), s_selection, none);

            // The second one is at another place, and does not scroll.
            var scroll = pane == 0 ? frame.Scroll : 1000;
            var first = scroll / LineHeight;
            for (var i = first; i <= first + Height / LineHeight + 1; i++)
            {
                canvas.Draw(_lines[i], Matrix3x2F64.CreateTranslation(left + 10, i * LineHeight - scroll));
            }
            canvas.EndClip();
        }
    }

    private static SceneColor GetColor(TextStyle style) => s_colors.First(color => color.Color == style.Color);

    // Good enough for the lines of the scene.
    private static void AddCode(TextLayoutBuilder builder, string code, TextStyle style)
    {
        for (var i = 0; i < code.Length;)
        {
            var end = i + 1;
            var color = s_plain;
            if (code.AsSpan(i).StartsWith("//"))
            {
                (end, color) = (code.Length, s_comment);
            }
            else if (code[i] == '"')
            {
                (end, color) = (code.IndexOf('"', end) + 1, s_string);
            }
            else if (char.IsLetterOrDigit(code[i]) || code[i] == '_')
            {
                while (end < code.Length && (char.IsLetterOrDigit(code[end]) || code[end] == '_'))
                {
                    end++;
                }
                var word = code[i..end];
                color = char.IsDigit(word[0]) ? s_number : s_keywords.Contains(word) ? s_keyword : char.IsUpper(word[0]) ? s_type : s_plain;
            }
            builder.Append(code.AsSpan(i, end - i), style with { Color = color.Color });
            i = end;
        }
    }
}
