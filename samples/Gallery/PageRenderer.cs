using XenoAtom.Drawing;
using XenoAtom.Drawing.Vulkan;
using XenoAtom.Graphics;

namespace Gallery;

/// <summary>Draws pages into a framebuffer. It keeps the renderer, the recorder and the command buffer, so a frame allocates nothing.</summary>
internal sealed class PageRenderer(GraphicsDevice device) : IDisposable
{
    private readonly VulkanRenderer _renderer = new(device);
    private readonly CommandBuffer _commands = device.CreateCommandBuffer();
    private readonly PictureRecorder _recorder = new();

    /// <summary>Records a page in the middle of a framebuffer, as large as it fits.</summary>
    /// <param name="page">The page.</param>
    /// <param name="seconds">The time of an animation.</param>
    /// <param name="framebuffer">What to draw into.</param>
    /// <returns>The commands to submit, before the next call.</returns>
    public CommandBuffer Record(Page page, double seconds, Framebuffer framebuffer)
    {
        _recorder.Clear();
        page.Draw(_recorder, seconds);

        var scale = Math.Min(framebuffer.Width / Page.Width, framebuffer.Height / Page.Height);
        var options = new RenderOptions
        {
            Background = page.Background,
            Transform = Matrix3x2F64.CreateScale(scale) * Matrix3x2F64.CreateTranslation(Math.Round((framebuffer.Width - Page.Width * scale) / 2), Math.Round((framebuffer.Height - Page.Height * scale) / 2)),
            SubpixelOrder = page.SubpixelOrder,
        };

        _commands.Begin();
        _renderer.Render(_commands, framebuffer, _recorder, options);
        _commands.End();
        return _commands;
    }

    public void Dispose()
    {
        _commands.Dispose();
        _renderer.Dispose();
    }
}
