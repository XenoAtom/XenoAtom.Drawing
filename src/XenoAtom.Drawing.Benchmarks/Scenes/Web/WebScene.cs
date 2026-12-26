namespace XenoAtom.Drawing.Benchmarks.Scenes.Web;

/// <summary>
/// A page of the web as an engine gives it to a renderer. Each part that changes together is a picture, in CSS pixels. Each frame records a small tree again: the
/// clips, layers and matrices, and these pictures in them. So a frame that scrolls or moves records only this tree.
/// </summary>
/// <remarks>
/// The pages are made up, with texts and images of our own. Their proportions are the ones of common pages, from the Web Almanac of the HTTP Archive: the number of
/// elements and images, the sizes of both, the number of fonts, and which effects are common.
/// </remarks>
internal abstract class WebScene : Scene
{
    /// <summary>The number of pixels for each CSS pixel, as on most screens of phones and laptops.</summary>
    protected const int Scale = 2;

    protected const int ViewWidth = Width / Scale;
    protected const int ViewHeight = Height / Scale;

    public sealed override bool MovesByItself => true;

    public sealed override IReadOnlyList<FrameKind> Kinds => Enum.GetValues<FrameKind>();

    public sealed override void Load(SceneCanvas canvas)
    {
        using var painter = new WebPainter(canvas);
        Load(painter);
    }

    /// <summary>Records the parts of the page.</summary>
    protected abstract void Load(WebPainter painter);

    /// <summary>Gets the matrix for a part whose upper left corner is at a place of the window.</summary>
    protected static Matrix3x2F64 At(double x, double y) => new(Scale, 0, 0, Scale, x * Scale, y * Scale);

    /// <summary>Gets the matrix for a part that grows and turns around its middle.</summary>
    /// <param name="center">The middle, in the window.</param>
    /// <param name="scale">The scale of the part.</param>
    /// <param name="radians">By how much it is turned.</param>
    /// <param name="width">The width of the part.</param>
    /// <param name="height">The height of the part.</param>
    protected static Matrix3x2F64 Around(PointF64 center, double scale, double radians, double width, double height)
    {
        var (sin, cos) = Math.SinCos(radians);
        (sin, cos) = (sin * scale * Scale, cos * scale * Scale);
        return new(cos, sin, -sin, cos, center.X * Scale - (width * cos - height * sin) / 2, center.Y * Scale - (width * sin + height * cos) / 2);
    }

    /// <summary>Starts a layer for a part that fades in or out. Without a need for it, there is none, as in each engine.</summary>
    /// <returns>If there is a layer, for <see cref="EndFade"/>.</returns>
    protected static bool BeginFade(SceneCanvas canvas, RectF64 bounds, double opacity, in Matrix3x2F64 matrix)
    {
        if (opacity >= 1)
        {
            return false;
        }
        canvas.BeginLayer(bounds, (float)opacity, BlendMode.SourceOver, matrix);
        return true;
    }

    protected static void EndFade(SceneCanvas canvas, bool hasLayer)
    {
        if (hasLayer)
        {
            canvas.EndLayer();
        }
    }

    /// <summary>Gets the opacity of a part that fades in, again and again. In frame 0 it is there, so a page that does not move shows all of its parts.</summary>
    protected static double GetOpacity(int index, int frameCount) => index % frameCount == 0 ? 1 : Ease(GetProgress(index, frameCount));

    /// <summary>Gets how far an animation is that starts again after some frames, from 0 to 1.</summary>
    protected static double GetProgress(int index, int frameCount) => (double)(index % frameCount) / frameCount;

    /// <summary>Gets the curve <c>ease-in-out</c>, nearly.</summary>
    protected static double Ease(double progress) => progress * progress * (3 - 2 * progress);
}
