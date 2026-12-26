using System.Numerics;

namespace XenoAtom.Drawing.Testing;

/// <summary>What a picture of <see cref="FineParts"/> shows.</summary>
public enum FinePart
{
    /// <summary>White rows with an odd height, as in a table. Each one begins where the one before it ends.</summary>
    Rows,

    /// <summary>The same rows on a black rectangle.</summary>
    RowsOnBlack,

    /// <summary>A white rectangle that covers a black one.</summary>
    CoveredRect,

    /// <summary>White rectangles with a width of one pixel, and as much space between them.</summary>
    Stripes,

    /// <summary>White and black stripes of one pixel, from a gradient that repeats.</summary>
    StripesOfAGradient,

    /// <summary>White and black pixels of an image that is not mixed.</summary>
    PixelsOfAnImage,
}

/// <summary>Blurred pictures for the tests of all renderers. Their pixels before the blur are known without one.</summary>
/// <remarks>
/// All edges are between two pixels of the target. If a renderer drew the content of the blur with larger pixels, some edges would be inside of one: it
/// would show what is below two shapes that share an edge, and a color that is read at one place would stand for the ones beside it.
/// </remarks>
public static class FineParts
{
    // Beyond the target, so that the blur has no edge there. The pixels of all pictures are in it.
    private const int Margin = 140;
    private const int RowHeight = 23;
    private static readonly RectF64 s_all = new(-101, -101, 261, 221);
    private static readonly RectF64 s_rect = new(31, 21, 121, 91);
    private static readonly RectF64 s_image = new(41, 31, 105, 95);

    /// <summary>Gets the size of the target.</summary>
    public static Size32 Size => new(160, 120);

    /// <summary>Gets deviations right after the ones where a blur halves its picture once more, and some between them.</summary>
    public static ReadOnlySpan<double> Deviations => [3.2, 6.4, 9, 12.8, 18, 25.6];

    /// <summary>Creates a picture with a blur.</summary>
    /// <param name="part">What it shows.</param>
    /// <param name="deviation">The standard deviation of the blur in pixels.</param>
    public static Picture CreatePicture(FinePart part, double deviation)
    {
        var recorder = new PictureRecorder();
        using (recorder.Layer(new LayerOptions { Blur = 2 * deviation }))
        {
            Draw(recorder, part);
        }
        return recorder.Finish();
    }

    /// <summary>Gets how far the pixels of a renderer are from the exact blur, in the largest number.</summary>
    /// <param name="pixels">The pixels of a target with <see cref="Size"/>, in linear light and multiplied by their alpha, row by row.</param>
    /// <param name="part">What the picture shows.</param>
    /// <param name="deviation">The standard deviation of the blur in pixels.</param>
    public static double GetError(ReadOnlySpan<Vector4> pixels, FinePart part, double deviation)
    {
        var (width, height) = (Size.Width + 2 * Margin, Size.Height + 2 * Margin);
        var content = new Vector4[width * height];
        for (var i = 0; i < content.Length; i++)
        {
            content[i] = GetPixel(part, i % width - Margin, i / width - Margin);
        }
        var expected = BlurReference.Blur(content, width, new(0, 0, width, height), Rect32.FromSize(Margin, Margin, Size.Width, Size.Height), new(deviation, deviation), repeatsEdge: false);
        var error = 0.0;
        for (var i = 0; i < expected.Length; i++)
        {
            error = Math.Max(error, Vector4D.GetError(expected[i], pixels[i]));
        }
        return error;
    }

    private static void Draw(PictureRecorder recorder, FinePart part)
    {
        switch (part)
        {
            case FinePart.Rows or FinePart.RowsOnBlack:
                if (part == FinePart.RowsOnBlack)
                {
                    recorder.FillRect(s_all, Colors.Black);
                }
                for (var top = s_all.Top; top < s_all.Bottom; top += RowHeight)
                {
                    recorder.FillRect(new(s_all.Left, top, s_all.Right, Math.Min(top + RowHeight, s_all.Bottom)), Colors.White);
                }
                break;
            case FinePart.CoveredRect:
                recorder.FillRect(s_rect, Colors.Black);
                recorder.FillRect(s_rect, Colors.White);
                break;
            case FinePart.Stripes:
                for (var left = s_rect.Left; left < s_rect.Right; left += 2)
                {
                    recorder.FillRect(new(left, s_rect.Top, left + 1, s_rect.Bottom), Colors.White);
                }
                break;
            case FinePart.StripesOfAGradient:
                recorder.FillRect(s_all, new LinearGradient(new(1, 0), new(3, 0), [new(0, Colors.White), new(0.5, Colors.White), new(0.5, Colors.Black), new(1, Colors.Black)]) { Spread = GradientSpread.Repeat });
                break;
            case FinePart.PixelsOfAnImage:
                var image = Bitmap.Create(new((int)s_image.Width, (int)s_image.Height), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight, (int)s_image.Width, static (numbers, width) =>
                {
                    for (var i = 0; i < numbers.Length; i++)
                    {
                        numbers[i] = i % 4 == 3 || IsWhite(i / 4 % width, i / 4 / width) ? (byte)255 : (byte)0;
                    }
                });
                recorder.DrawImage(image, s_image, new ImageOptions { Filter = ImageFilter.Nearest });
                break;
        }
    }

    // The same without a renderer.
    private static Vector4 GetPixel(FinePart part, int x, int y)
    {
        var (isInside, isWhite) = part switch
        {
            FinePart.CoveredRect => (IsIn(s_rect), true),
            FinePart.Stripes => (IsIn(s_rect) && (x - (int)s_rect.Left) % 2 == 0, true),
            FinePart.StripesOfAGradient => (IsIn(s_all), x % 2 != 0),
            FinePart.PixelsOfAnImage => (IsIn(s_image), IsWhite(x - (int)s_image.Left, y - (int)s_image.Top)),
            _ => (IsIn(s_all), true),
        };
        return !isInside ? default : isWhite ? Vector4.One : Vector4.UnitW;

        bool IsIn(RectF64 rect) => x >= rect.Left && x < rect.Right && y >= rect.Top && y < rect.Bottom;
    }

    private static bool IsWhite(int column, int row) => ((column + row) & 1) == 0;
}
