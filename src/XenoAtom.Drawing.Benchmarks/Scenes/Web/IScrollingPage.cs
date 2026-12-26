namespace XenoAtom.Drawing.Benchmarks.Scenes.Web;

/// <summary>
/// A page whose long part scrolls below others that stay in the window. An engine can draw it again in each frame, or keep the pixels of the long part and only move them.
/// <see cref="Scene.Draw"/> draws both parts, one after the other.
/// </summary>
internal interface IScrollingPage
{
    /// <summary>Draws the part that scrolls, with the color of the page behind it.</summary>
    void DrawContent(SceneCanvas canvas, SceneFrame frame);

    /// <summary>Draws what stays in the window, over the other part.</summary>
    void DrawFixed(SceneCanvas canvas, SceneFrame frame);
}
