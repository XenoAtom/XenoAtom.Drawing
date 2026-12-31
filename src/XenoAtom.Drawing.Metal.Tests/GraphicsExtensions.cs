namespace XenoAtom.Drawing.Gpu.Tests;

/// <summary>What the tests of all backends call and the renderer does not.</summary>
internal static class GraphicsExtensions
{
    public static TextureView CreateTextureView(this GraphicsDevice device, Texture texture) => device.CreateTextureView(new TextureViewDescription(texture));

    public static void Unmap(this GraphicsDevice device, Texture texture, uint _) => device.Unmap(texture);
}
