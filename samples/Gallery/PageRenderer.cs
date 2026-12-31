using XenoAtom.Drawing;
using XenoAtom.Drawing.Vulkan;
using XenoAtom.Graphics;

namespace Gallery;

/// <summary>Draws the frames of a window, or of a texture, with Vulkan, and in each one only what has changed. A frame allocates nothing.</summary>
internal sealed class PageRenderer(GraphicsDevice device) : IDisposable
{
    private readonly VulkanRenderer _renderer = new(device);
    private readonly CommandBuffer _commands = device.CreateCommandBuffer();
    private readonly PageRecorder _page = new();
    private RenderResult _result;

    /// <inheritdoc cref="PageRecorder.Update"/>
    public bool Update(Page page, double seconds, uint width, uint height, OutputColor output = default) => _page.Update(page, seconds, width, height, output);

    /// <summary>Draws what a framebuffer lacks of the frame.</summary>
    /// <param name="framebuffer">What to draw into. It has the size of <see cref="Update"/>.</param>
    /// <param name="age">How many frames ago it had the last one, or 0 if nobody knows what is in it.</param>
    /// <returns>The commands to submit, before the next call.</returns>
    public CommandBuffer Render(Framebuffer framebuffer, int age)
    {
        _commands.Begin();
        _result = _renderer.Render(_commands, framebuffer, _page.Recorder, _page.GetOptions(age));
        _commands.End();
        return _commands;
    }

    /// <summary>Says that the frame is shown. Without this call, the next one also draws its changes.</summary>
    public void EndFrame() => _page.EndFrame(_result);

    /// <inheritdoc cref="PageRecorder.Invalidate"/>
    public void Invalidate() => _page.Invalidate();

    public void Dispose()
    {
        _commands.Dispose();
        _renderer.Dispose();
    }
}
