using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using XenoAtom.Drawing.Testing.Svg;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Draws the test suite of resvg, and compares it with the pictures of resvg.</summary>
[TestClass]
public sealed class SvgTests
{
    public required TestContext TestContext { get; init; }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void Suite_AgreesWithResvg(PainterKind kind)
    {
        var start = Stopwatch.GetTimestamp();
        GpuTarget? target = null;
        using var renderer = kind == PainterKind.Cpu ? null : new VulkanRenderer(GpuTarget.Device);
        var bitmapRenderer = new BitmapRenderer();
        // XENOATOM_DRAWING_SVG_OUTPUT is a folder for all results and for pictures of what differs, in a folder for each renderer
        var folder = Environment.GetEnvironmentVariable("XENOATOM_DRAWING_SVG_OUTPUT");
        folder = folder is null ? null : Directory.CreateDirectory(Path.Combine(folder, $"{kind}")).FullName;
        var results = SvgSuite.Run((picture, size, space) =>
        {
            var options = new RenderOptions { BlendSpace = space };
            if (renderer is null)
            {
                var pixels = new ColorRgba8[size.Width * size.Height];
                bitmapRenderer.Render(new BitmapSpan(MemoryMarshal.AsBytes(pixels.AsSpan()), size, size.Width * 4, BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight), picture, options);
                return ToPremultiplied(pixels);
            }
            if (space == BlendSpace.Linear)
            {
                return ToPremultiplied(MemoryMarshal.Cast<byte, ColorRgba8>(renderer.RenderToBitmap(picture, size.Width, size.Height, options).Pixels).ToArray());
            }
            target ??= new(size.Width, size.Height, hasDepth: true, PixelFormat.R8_G8_B8_A8_UNorm);
            return target.Draw<ColorRgba8>(commands => renderer.Render(commands, target.Framebuffer, picture, options));
        }, folder);
        target?.Dispose();
        // So that the CI shows it, where the software driver is slow
        TestContext.DisplayMessage(MessageLevel.Warning, string.Create(CultureInfo.InvariantCulture, $"{kind}: the SVG files took {Stopwatch.GetElapsedTime(start).TotalSeconds:0.0} s"));

        // How much room each GPU leaves to the limits
        string GetLargest(string name, Func<SvgResult, double> getValue, double limit) => results.Where(result => result.Outcome == SvgOutcome.Same).MaxBy(getValue) is { } largest
            ? string.Create(CultureInfo.InvariantCulture, $"{name} {getValue(largest):0.0000} of {limit} ({largest.Name})") : "";
        TestContext.DisplayMessage(MessageLevel.Warning, $"{kind}: the largest values of the files that agree: " + string.Join(", ", GetLargest("one pixel", result => result.Values.Pixel, SvgComparison.MaxShare),
            GetLargest("mean square", result => result.Values.Square, SvgComparison.MaxSquare), GetLargest("mean", result => result.Values.Mean, SvgComparison.MaxMean)));

        Assert.AreEqual("", string.Join(Environment.NewLine, results.Where(result => result.Outcome == SvgOutcome.Different).Select(result => $"{result.Name}: {result.Text}")));

        // Without the counts, nobody would see that the reader gives up a file
        int Count(SvgOutcome outcome) => results.Count(result => result.Outcome == outcome);
        Assert.AreEqual((1129, 123, 59), (Count(SvgOutcome.Same), Count(SvgOutcome.Explained), Count(SvgOutcome.NotSupported)));

        // As in the target of the GPU: the numbers of sRGB are multiplied
        static ColorRgba8[] ToPremultiplied(ColorRgba8[] pixels)
        {
            foreach (ref var pixel in pixels.AsSpan())
            {
                pixel = new(Multiply(pixel.R, pixel.A), Multiply(pixel.G, pixel.A), Multiply(pixel.B, pixel.A), pixel.A);
            }
            return pixels;
        }

        static byte Multiply(byte number, byte alpha) => (byte)((number * alpha * 2 + 255) / 510);
    }

    [TestMethod]
    [DataRow(0.0, 0, true)]
    [DataRow(0.0, 2, true)] // Two roundings
    [DataRow(0.0, 5, false)]
    [DataRow(0.1, 0, true)] // The tolerance of a curve
    [DataRow(0.3, 0, false)]
    public void Comparison_FindsSmallFaults(double move, int color, bool isSame)
    {
        var expected = new Bitmap(new(200, 200), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight, MemoryMarshal.AsBytes<ColorRgba8>(DrawSquare(0, 0)));
        var comparison = new SvgComparison(expected, DrawSquare(move, color), 200);
        Assert.AreEqual(isSame, comparison.IsSame, comparison.ToString());

        // A square of 30 pixels in the frame that the files have
        static ColorRgba8[] DrawSquare(double move, int color)
        {
            var pixels = new ColorRgba8[200 * 200];
            for (var i = 0; i < pixels.Length; i++)
            {
                var (x, y) = (i % 200, i / 200);
                var coverage = y is >= 80 and < 110 ? Math.Clamp(x + 1 - (80 + move), 0, 1) - Math.Clamp(x + 1 - (110 + move), 0, 1) : 0;
                var value = (byte)Math.Round(255 - coverage * (155 - color));
                pixels[i] = x is 0 or 199 || y is 0 or 199 ? new(0, 0, 0, 255) : new(value, value, value, 255);
            }
            return pixels;
        }
    }
}
