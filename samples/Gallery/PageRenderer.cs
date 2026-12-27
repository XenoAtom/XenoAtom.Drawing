using XenoAtom.Drawing;
using XenoAtom.Drawing.Vulkan;
using XenoAtom.Graphics;

namespace Gallery;

/// <summary>
/// Draws the frames of a window, or of a texture, and in each one only what has changed. It keeps the renderer, the recorder, the history and the
/// command buffer, so a frame allocates nothing.
/// </summary>
internal sealed class PageRenderer(GraphicsDevice device) : IDisposable
{
    private readonly VulkanRenderer _renderer = new(device);
    private readonly CommandBuffer _commands = device.CreateCommandBuffer();
    private readonly PictureRecorder _recorder = new();
    private readonly RedrawHistory _history = new();
    private RenderOptions _options;
    private Size32 _size;
    private RenderResult _result;

    /// <summary>Records the next frame: a page in the middle of the target, as large as it fits.</summary>
    /// <param name="page">The page.</param>
    /// <param name="seconds">The time of an animation.</param>
    /// <param name="width">The width of the target in pixels.</param>
    /// <param name="height">The height of the target.</param>
    /// <param name="output">How colors are converted for the display.</param>
    /// <returns>Whether it differs from the last frame. If not, there is nothing to draw.</returns>
    public bool Update(Page page, double seconds, uint width, uint height, OutputColor output = default)
    {
        _recorder.Clear();
        page.Draw(_recorder, seconds);

        var scale = Math.Min(width / Page.Width, height / Page.Height);
        _options = new RenderOptions
        {
            Background = page.Background,
            Transform = Matrix3x2F64.CreateScale(scale) * Matrix3x2F64.CreateTranslation(Math.Round((width - Page.Width * scale) / 2), Math.Round((height - Page.Height * scale) / 2)),
            Output = output,
        };
        _size = new Size32((int)width, (int)height);
        _history.Update(_recorder, _options);
        return _history.HasChanges(_size);
    }

    /// <summary>Draws what a framebuffer lacks of the frame.</summary>
    /// <param name="framebuffer">What to draw into. It has the size of <see cref="Update"/>.</param>
    /// <param name="age">How many frames ago it had the last one, or 0 if nobody knows what is in it.</param>
    /// <returns>The commands to submit, before the next call.</returns>
    public CommandBuffer Render(Framebuffer framebuffer, int age)
    {
        _commands.Begin();
        _result = _renderer.Render(_commands, framebuffer, _recorder, _options with { Area = _history.GetArea(_size, age) });
        _commands.End();
        return _commands;
    }

    /// <summary>Says that the frame is shown. Without this call, the next one also draws its changes.</summary>
    public void EndFrame() => _history.EndFrame(_result);

    /// <summary>Makes the next frame a complete one, also if the page stays the same.</summary>
    public void Invalidate() => _history.Invalidate();

    public void Dispose()
    {
        _commands.Dispose();
        _renderer.Dispose();
    }
}
