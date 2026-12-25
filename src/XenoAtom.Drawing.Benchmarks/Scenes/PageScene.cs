using XenoAtom.Drawing.Text;

namespace XenoAtom.Drawing.Benchmarks.Scenes;

/// <summary>A page full of small text on a screen without a scale: columns with 14 pixels, and some titles.</summary>
internal sealed class PageScene : Scene
{
    private const int ColumnCount = 4;

    private static readonly SceneColor s_background = new ColorRgba8(255, 255, 255);
    private static readonly SceneColor s_text = new ColorRgba8(30, 30, 34);
    private static readonly SceneColor s_title = new ColorRgba8(150, 40, 30);

    private object _page = null!;

    public override string Name => "Page";

    public override void Load(SceneCanvas canvas)
    {
        using var builder = new TextLayoutBuilder(FontCollection.Empty);
        var style = new TextStyle(new Font(SceneText.Regular.Face, 14), s_text.Color);
        var titleStyle = new TextStyle(new Font(SceneText.Regular.Face, 40), s_title.Color);
        const int width = Width / ColumnCount;
        _page = canvas.CreatePicture(canvas =>
        {
            for (var column = 0; column < ColumnCount; column++)
            {
                double y = 30;
                for (var i = 0; y < Height * 1.5; i++)
                {
                    var seed = column * 100 + i;
                    Add(builder.Clear().Append(SceneText.CreateText(seed, 4), titleStyle).Build(new() { MaxWidth = width - 80, MaxLines = 1 }), s_title);
                    Add(builder.Clear().Append(SceneText.CreateText(seed, 300), style).Build(new() { MaxWidth = width - 80, LineHeight = 20, Alignment = TextAlignment.Justify }), s_text);
                    y += 20;
                }

                void Add(TextLayout layout, SceneColor color)
                {
                    SceneText.Draw(canvas, layout, SceneText.Regular, _ => color, Matrix3x2F64.CreateTranslation(column * width + 40, Math.Round(y)));
                    y += layout.Height + 10;
                }
            }
        });
    }

    public override void Draw(SceneCanvas canvas, SceneFrame frame)
    {
        canvas.FillRect(new(0, 0, Width, Height), s_background, Matrix3x2F64.Identity);
        canvas.Draw(_page, Matrix3x2F64.CreateTranslation(0, -frame.Scroll));
    }
}
