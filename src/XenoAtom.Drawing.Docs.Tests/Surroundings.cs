#pragma warning disable IDE1006 // The names are the ones of the docs
#pragma warning disable CS0649 // Nothing sets most of them
using System.Diagnostics.CodeAnalysis;
using XenoAtom.Drawing.Text;
using XenoAtom.Drawing.Vulkan;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Docs.Tests;

/// <summary>
/// What the code in the docs takes from the program around it. Each block is compiled as a method of a class that derives from this one. A block
/// that declares one of these names itself hides it. Keep the list short: a reader does not see it, so each name must say what it is.
/// </summary>
public abstract class Surroundings
{
    // What draws, and where
    protected PictureRecorder recorder = null!;
    protected Picture picture = null!;
    protected GraphicsDevice device = null!;
    protected VulkanRenderer renderer = null!;
    protected CommandBuffer commands = null!;
    protected Swapchain swapchain = null!;
    protected SurfaceSwapchain window = null!;
    protected nint windowHandle;
    protected RenderOptions options;
    protected double scaleOfTheScreen;
    protected RedrawHistory history = null!;
    protected Size32 size;

    // What is drawn
    protected Picture list = null!;
    protected Picture mask = null!;
    protected double scroll;
    protected bool isHovered;
    protected RectF64 card;
    protected RectF64 field;
    protected RectF64 circle;
    protected RectF64 box;
    protected GeometryPath leaf = null!;
    protected GeometryPath ring = null!;
    protected GeometryPath heart = null!;
    protected Stroke dashed;
    protected TextLayout layout = null!;
    protected PointF64 mouse;
    protected FontFace face = null!;
    protected Font font = null!;

    // Paints and images
    protected PointF64 center;
    protected GradientStop[] stops = null!;
    protected Gradient gradient = null!;
    protected Bitmap photo = null!;
    protected Bitmap thumbnail = null!;
    protected Bitmap sheet = null!;
    protected Bitmap icon = null!;
    protected Bitmap button = null!;
    protected Bitmap frame = null!;
    protected Bitmap paper = null!;
    protected WritableBitmap plot = null!;
    protected ImageSlot slot = null!;
    protected BitmapDecoder decoder = null!;
    protected WritableBitmap target = null!;
    protected byte[] pixels = null!;
    protected byte[] planeY = null!;
    protected byte[] planeUV = null!;
    protected nint sharedHandle;
    protected Texture sceneTexture = null!;
    protected Framebuffer sceneFramebuffer = null!;

    // Values
    protected Matrix3x2F64 matrix;
    protected Matrix3x2F64 start;
    protected Matrix3x2F64 end;
    protected double amount;
    protected PointF64[] points = null!;
    protected PointF64[] result = null!;
    protected Color[] colors = null!;
    protected ColorRgba8[] colors8 = null!;

    // Files
    protected Stream upload = null!;
    protected CancellationToken cancellationToken;

    protected abstract void DrawFrame(PictureRecorder recorder);

    protected abstract void DrawScene(CommandBuffer commands, Framebuffer framebuffer);

    protected abstract int AcquireImage();

    protected abstract RenderResult DrawAndPresent(PictureRecorder recorder, RenderOptions options, PixelArea area);

    protected abstract bool TryReadInfo(ReadOnlySpan<byte> data, [NotNullWhen(true)] out BitmapInfo? info);

    protected abstract byte[] DecodePixels(ReadOnlySpan<byte> data, CancellationToken cancellationToken);

    protected sealed class MyTiffCodec : IBitmapCodec
    {
        public string Name => "TIFF";

        public IReadOnlyList<string> FileExtensions => [".tiff", ".tif"];

        public bool CanDecode(ReadOnlySpan<byte> header) => false;

        public bool TryReadInfo(ReadOnlySpan<byte> data, [NotNullWhen(true)] out BitmapInfo? info) => throw new NotImplementedException();

        public Bitmap Decode(ReadOnlySpan<byte> data, BitmapDecodeOptions options, CancellationToken cancellationToken) => throw new NotImplementedException();
    }
}
