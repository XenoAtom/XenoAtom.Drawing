namespace XenoAtom.Drawing.Gpu.Tests;

internal sealed partial class TestVideo
{
    /// <summary>Creates one texture with both planes, as a hardware decoder does. The frame is in its last layer.</summary>
    /// <param name="device">The device, which has the format.</param>
    /// <param name="format">NV12 for 8 bits, or P010 for the upper 10 bits of 16.</param>
    /// <param name="layers">How many frames the texture has.</param>
    public VideoTextures CreatePlanarTexture(GraphicsDevice device, PixelFormat format, uint layers)
    {
        var (width, height) = ((uint)PlaneSize.Width, (uint)PlaneSize.Height);
        var texture = device.CreateTexture(TextureDescription.Texture2D(width, height, 1, layers, format, TextureUsage.Sampled));
        _objects.Add(texture);
        var rowLength = PlaneSize.Width * (format == PixelFormat.P010 ? 2 : 1);
        byte[] pixels = [.. RemovePadding(_y, _strides.Y, rowLength), .. RemovePadding(_u, _strides.Chroma, rowLength)];
        for (var layer = 0u; layer < layers; layer++)
        {
            device.UpdateTexture(texture, layer == layers - 1 ? pixels : new byte[pixels.Length], 0, 0, 0, width, height, 1, 0, layer);
        }
        return new(Create(0), Create(1));

        TextureView Create(int plane)
        {
            var view = device.CreatePlaneView(texture, plane, layers - 1);
            _objects.Add(view);
            return view;
        }
    }
}
