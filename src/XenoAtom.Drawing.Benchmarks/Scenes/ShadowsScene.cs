namespace XenoAtom.Drawing.Benchmarks.Scenes;

/// <summary>48 cards with two shadows each, and a dialog with a wide one over them.</summary>
internal sealed class ShadowsScene : Scene
{
    private static readonly SceneColor s_background = new ColorRgba8(245, 246, 250);
    private static readonly SceneColor s_card = new ColorRgba8(255, 255, 255);
    private static readonly SceneColor s_accent = new ColorRgba8(60, 100, 220);
    private static readonly SceneColor s_near = new ColorRgba8(0, 0, 0, 50);
    private static readonly SceneColor s_far = new ColorRgba8(0, 0, 0, 40);

    public override string Name => "Shadows";

    public override void Load(SceneCanvas canvas)
    {
    }

    public override void Draw(SceneCanvas canvas, SceneFrame frame)
    {
        canvas.FillRect(new(0, 0, Width, Height), s_background, Matrix3x2F64.Identity);
        for (var i = 0; i < 48; i++)
        {
            var place = Matrix3x2F64.CreateTranslation(40 + i % 8 * 380, 40 + i / 8 * 340 - frame.Scroll % 100);
            canvas.DrawShadow(new(0, 12, 330, 302), 16, 16, s_far, place);
            canvas.DrawShadow(new(0, 2, 330, 292), 16, 2, s_near, place);
            canvas.FillRoundedRect(new(0, 0, 330, 290), 16, s_card, place);
            canvas.FillEllipse(new(20, 20, 80, 80), s_accent, place);
        }
        canvas.DrawShadow(new(800, 540, 2272, 1590), 32, 64, s_far, Matrix3x2F64.Identity);
        canvas.FillRoundedRect(new(800, 500, 2272, 1550), 32, s_card, Matrix3x2F64.Identity);
    }
}
