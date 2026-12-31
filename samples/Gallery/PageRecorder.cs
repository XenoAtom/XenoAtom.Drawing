using XenoAtom.Drawing;

namespace Gallery;

/// <summary>
/// Records the frames of a window, or of a texture, and knows what has changed since the last ones. It keeps the recorder and the history, so a frame allocates
/// nothing.
/// </summary>
internal sealed class PageRecorder
{
    private readonly RedrawHistory _history = new();
    private RenderOptions _options;
    private Size32 _size;

    /// <summary>Gets what to draw.</summary>
    public PictureRecorder Recorder { get; } = new();

    /// <summary>Records the next frame: a page in the middle of the target, as large as it fits.</summary>
    /// <param name="page">The page.</param>
    /// <param name="seconds">The time of an animation.</param>
    /// <param name="width">The width of the target in pixels.</param>
    /// <param name="height">The height of the target.</param>
    /// <param name="output">How colors are converted for the display.</param>
    /// <returns>Whether it differs from the last frame. If not, there is nothing to draw.</returns>
    public bool Update(Page page, double seconds, uint width, uint height, OutputColor output = default)
    {
        Recorder.Clear();
        page.Draw(Recorder, seconds);

        var scale = Math.Min(width / Page.Width, height / Page.Height);
        _options = new RenderOptions
        {
            Background = page.Background,
            Transform = Matrix3x2F64.CreateScale(scale) * Matrix3x2F64.CreateTranslation(Math.Round((width - Page.Width * scale) / 2), Math.Round((height - Page.Height * scale) / 2)),
            Output = output,
        };
        _size = new Size32((int)width, (int)height);
        _history.Update(Recorder, _options);
        return _history.HasChanges(_size);
    }

    /// <summary>Gets the options to draw what a target lacks of the frame.</summary>
    /// <param name="age">How many frames ago the target had the last one, or 0 if nobody knows what is in it.</param>
    public RenderOptions GetOptions(int age) => _options with { Area = _history.GetArea(_size, age) };

    /// <summary>Says that the frame is shown. Without this call, the next one also draws its changes.</summary>
    /// <param name="result">What the renderer has returned.</param>
    public void EndFrame(in RenderResult result) => _history.EndFrame(result);

    /// <summary>Makes the next frame a complete one, also if the page stays the same.</summary>
    public void Invalidate() => _history.Invalidate();
}
