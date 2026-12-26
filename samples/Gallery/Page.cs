using XenoAtom.Drawing;

namespace Gallery;

/// <summary>
/// A page is a picture of 800 × 500 units. Its constructor makes the paths, the paints and the texts, and keeps them. So a frame allocates
/// nothing, and the renderer finds on the GPU what it has already drawn.
/// </summary>
internal abstract class Page
{
    public const double Width = 800;
    public const double Height = 500;

    /// <summary>Gets whether the page looks different at another time.</summary>
    public virtual bool IsAnimated => false;

    /// <summary>Gets the color below the page, which also fills the rest of a window around it.</summary>
    public virtual Color Background { get; } = Color.Parse("#f7f8fc");

    /// <summary>Gets the order of the colors in a pixel of the screen, for a page with LCD text.</summary>
    public virtual SubpixelOrder SubpixelOrder => SubpixelOrder.None;

    /// <summary>Records the page.</summary>
    /// <param name="recorder">What takes the shapes.</param>
    /// <param name="seconds">The time since the page was opened, for an animation.</param>
    public abstract void Draw(PictureRecorder recorder, double seconds);
}
