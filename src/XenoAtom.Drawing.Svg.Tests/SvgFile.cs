using System.Runtime.InteropServices;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Text;

namespace XenoAtom.Drawing.Svg.Tests;

/// <summary>What the tests share: files, and the pixels of their pictures.</summary>
internal static class SvgFile
{
    public static FontCollection Fonts { get; } = FontCollection.FromFaces(FontFace.Load(TestFonts.GetPath(TestFonts.NotoSans)), FontFace.Load(TestFonts.GetPath(TestFonts.Hebrew)));

    /// <summary>The options without the fonts of the computer, which are not the same everywhere.</summary>
    public static SvgOptions Options { get; } = new() { Fonts = Fonts };

    /// <summary>Gets a file of 100 x 100 units with some elements.</summary>
    public static string Create(string content) => $"""<svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" width="100" height="100">{content}</svg>""";

    public static SvgPicture Read(string content) => SvgPicture.Parse(Create(content), Options);

    public static string[] GetOmissions(string content) => [.. Read(content).Omissions.ToArray().Select(omission => omission.Feature)];

    /// <summary>Draws a file with one pixel for each unit.</summary>
    public static Pixels Draw(string content) => Draw(Read(content));

    public static Pixels Draw(SvgPicture svg, double scale = 1)
    {
        var size = new Size32((int)Math.Ceiling(svg.Size.Width * scale), (int)Math.Ceiling(svg.Size.Height * scale));
        var recorder = new PictureRecorder();
        recorder.Draw(svg.Picture, Matrix3x2F64.CreateScale(scale));
        var bitmap = recorder.ToBitmap(size, new RenderOptions { BlendSpace = BlendSpace.EncodedSrgb }).ConvertTo(BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
        return new(MemoryMarshal.Cast<byte, ColorRgba8>(bitmap.Pixels).ToArray(), size.Width);
    }

    /// <summary>Pixels with a straight alpha.</summary>
    public sealed record Pixels(ColorRgba8[] Values, int Width)
    {
        public ColorRgba8 this[int x, int y] => Values[y * Width + x];

        /// <summary>Gets a pixel as <c>rrggbb</c>, or <c>-</c> if it is transparent.</summary>
        public string GetHex(int x, int y) => this[x, y] is { A: > 0 } color ? $"{color.R:x2}{color.G:x2}{color.B:x2}" : "-";
    }
}
