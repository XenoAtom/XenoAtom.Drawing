namespace XenoAtom.Drawing.Benchmarks.Scenes;

/// <summary>What the content of a frame depends on.</summary>
/// <param name="Index">The number of the frame. Only scenes that move by themselves look at it.</param>
/// <param name="Scroll">By how many pixels the content of a scene is moved. A part of a pixel gives every edge and glyph another place in its pixels.</param>
internal readonly record struct SceneFrame(int Index, double Scroll);

/// <summary>A drawing of 3072 × 2048 pixels as programs have it, to measure renderers with. It is the same on every computer.</summary>
internal abstract class Scene
{
    public const int Width = 3072;
    public const int Height = 2048;

    // About 7.3 pixels, with a part that is another one in each of 250 frames. With 7.3, the same ten parts would come again and again, and a renderer could still have their tiles.
    private const double PartialStep = 7 + 79 / 256.0;

    /// <summary>Gets a short name.</summary>
    public abstract string Name { get; }

    /// <summary>Gets what Skia leaves out in this scene, so that its time is no target, or null if it does the same work.</summary>
    public virtual string? MissingInSkia => null;

    /// <summary>Gets the kinds of frames to measure.</summary>
    public virtual IReadOnlyList<FrameKind> Kinds => [FrameKind.First, FrameKind.Same, FrameKind.Scroll, FrameKind.Changed];

    /// <summary>Gets if parts of the scene move from one <see cref="SceneFrame.Index"/> to the next.</summary>
    public virtual bool MovesByItself => false;

    /// <summary>Gets what a renderer draws for a frame of a kind.</summary>
    /// <param name="kind">What changed since the frame before.</param>
    /// <param name="index">The number of the frame. After 250 frames, the same places and scales come again.</param>
    /// <param name="frame">What to record again.</param>
    /// <param name="matrix">The matrix for the picture of the first frame, if nothing is recorded again.</param>
    /// <returns>If the frame is recorded again.</returns>
    public bool TryGetFrame(FrameKind kind, int index, out SceneFrame frame, out Matrix3x2F64 matrix)
    {
        (frame, matrix) = (default, Matrix3x2F64.Identity);
        switch (kind)
        {
            case FrameKind.Scroll:
                frame = new(0, index % 250 * 7);
                return true;
            case FrameKind.ScrollByParts:
                frame = new(0, index % 250 * PartialStep);
                return true;
            case FrameKind.Changed when MovesByItself:
                frame = new(index, 0);
                return true;
            case FrameKind.Changed:
                matrix = Matrix3x2F64.CreateScale(0.95 + index % 250 * 0.0002);
                return false;
            default:
                return false;
        }
    }

    /// <summary>Makes the paths and pictures again, as if the scene was new.</summary>
    /// <param name="canvas">What draws the scene. It makes the pictures.</param>
    public abstract void Load(SceneCanvas canvas);

    /// <summary>Draws a frame.</summary>
    /// <param name="canvas">Where to draw, which is the canvas of <see cref="Load"/>.</param>
    /// <param name="frame">What to draw.</param>
    public abstract void Draw(SceneCanvas canvas, SceneFrame frame);

    /// <summary>Creates all scenes.</summary>
    public static Scene[] CreateAll() => [new DashboardScene(), new ListScene(), new IconScene(), new MapScene(), new MovingShapesScene(), new MixedShapesScene(RareThings.None), new MixedShapesScene(RareThings.Ground), new MixedShapesScene(RareThings.Clip), new MixedShapesScene(RareThings.Often), new EditorScene(), new PageScene(), new CutPicturesScene(), new FadingRowsScene(), new SmallGroupsScene(), new NestedLayersScene(), new BlendedCardsScene(), new ShadowsScene(), new SoftIconsScene(), new BlurredWindowScene(), new SlantedBlurScene(), new GlassCardsScene(), new SeamlessMapScene(),
        new Web.WebArticleScene(), new Web.WebShopScene(), new Web.WebTablesScene(), new Web.WebFeedScene(), new Web.WebAnimationsScene(), new Web.WebGameScene()];
}
