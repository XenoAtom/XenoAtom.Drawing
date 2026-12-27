using XenoAtom.Drawing;

namespace Gallery;

/// <summary>
/// A page is a picture of 800 × 500 units. Its constructor makes the paths, the paints and the texts, and keeps them. So a frame allocates
/// nothing, and the renderer finds on the GPU what it has already drawn.
/// </summary>
internal abstract class Page : IDisposable
{
    public const double Width = 800;
    public const double Height = 500;

    /// <summary>Gets whether the page looks different at another time.</summary>
    public virtual bool IsAnimated => false;

    /// <summary>Gets the color below the page, which also fills the rest of a window around it.</summary>
    public virtual Color Background => Palette.Paper;

    /// <summary>Gets the bitmap format used when saving this page as a PNG for the docs.</summary>
    public virtual BitmapFormat Format => BitmapFormat.Rgba8Srgb;

    /// <summary>Records the page.</summary>
    /// <param name="recorder">What takes the shapes.</param>
    /// <param name="seconds">The time since the page was opened, for an animation.</param>
    public abstract void Draw(PictureRecorder recorder, double seconds);

    /// <summary>Releases what a page still holds when it is closed, such as a decoder waiting for more bytes.</summary>
    public virtual void Dispose() { }

    /// <summary>Draws the white card behind a part of a page.</summary>
    protected static void DrawCard(PictureRecorder recorder, RectF64 bounds) => recorder.FillRoundedRect(new RoundedRectF64(bounds, 14), Colors.White);

    /// <summary>Draws a line around the outside of letters.</summary>
    protected static void StrokeOutside(PictureRecorder recorder, GeometryPath letters, Stroke stroke, Paint paint)
    {
        // A letter of a variable font has parts that lie over each other. The clip hides their lines, with the inner half of the stroke
        using (recorder.ClipOut(letters))
        {
            recorder.Stroke(letters, stroke with { Width = stroke.Width * 2 }, paint);
        }
    }

    /// <summary>Gets the square around a circle.</summary>
    protected static RectF64 GetCircle(PointF64 center, double radius) => RectF64.FromSize(center.X - radius, center.Y - radius, radius * 2, radius * 2);
}
