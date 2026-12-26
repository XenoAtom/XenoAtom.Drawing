namespace XenoAtom.Drawing.Benchmarks.Scenes;

/// <summary>What the content of a frame depends on.</summary>
/// <param name="Index">The number of the frame. Only shapes that move by themselves look at it.</param>
/// <param name="Scroll">By how many whole pixels the content of a scene is moved.</param>
internal readonly record struct SceneFrame(int Index, int Scroll);

/// <summary>A drawing of 3072 × 2048 pixels as programs have it, to measure renderers with. It is the same on every computer.</summary>
internal abstract class Scene
{
    public const int Width = 3072;
    public const int Height = 2048;

    /// <summary>Gets a short name.</summary>
    public abstract string Name { get; }

    /// <summary>Gets what Skia leaves out in this scene, so that its time is no target, or null if it does the same work.</summary>
    public virtual string? MissingInSkia => null;

    /// <summary>Makes the paths and pictures again, as if the scene was new.</summary>
    /// <param name="canvas">What draws the scene. It makes the pictures.</param>
    public abstract void Load(SceneCanvas canvas);

    /// <summary>Draws a frame.</summary>
    /// <param name="canvas">Where to draw, which is the canvas of <see cref="Load"/>.</param>
    /// <param name="frame">What to draw.</param>
    public abstract void Draw(SceneCanvas canvas, SceneFrame frame);

    /// <summary>Creates all scenes.</summary>
    public static Scene[] CreateAll() => [new DashboardScene(), new ListScene(), new IconScene(), new MapScene(), new MovingShapesScene(), new EditorScene(), new PageScene(), new CutPicturesScene(), new FadingRowsScene(), new SmallGroupsScene(), new NestedLayersScene(), new BlendedCardsScene(), new ShadowsScene(), new SoftIconsScene(), new BlurredWindowScene(), new SlantedBlurScene(), new GlassCardsScene(), new SeamlessMapScene()];
}
