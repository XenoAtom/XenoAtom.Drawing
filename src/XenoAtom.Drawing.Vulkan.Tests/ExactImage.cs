using System.Runtime.InteropServices;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Tests.Colors;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>An image with all its levels, and its color at any place, straight from the definitions and with <see cref="double"/>.</summary>
internal sealed class ExactImage
{
    private readonly List<(Size32 Size, Vector4D[] Pixels)> _levels = [];
    private readonly bool _isFloat;
    private readonly bool _isDisplayP3;

    public ExactImage(Bitmap bitmap, bool useDeviceTexels = false)
        : this(ReadExact(bitmap, useDeviceTexels && !bitmap.Format.NeedsFloat), bitmap.Size, bitmap.Format == BitmapFormat.RgbaF16Linear, bitmap.Format == BitmapFormat.Rgba8DisplayP3)
    {
    }

    private ExactImage(Vector4D[] pixels, Size32 size, bool isFloat, bool isDisplayP3)
    {
        var length = Math.Max(size.Width, size.Height);
        (_isFloat, _isDisplayP3, Size) = (isFloat, isDisplayP3, size);

        // An image that shares its texture has no levels below about 4 pixels.
        var count = length <= ImageLevels.MaxSharedSize ? Math.Max(1, (int)Math.Log2(length) - 1) : (int)Math.Log2(length) + 1;
        while (true)
        {
            _levels.Add((size, pixels));
            if (_levels.Count == count)
            {
                return;
            }
            (pixels, size) = (Reduce(pixels, size), new(Math.Max(1, size.Width / 2), Math.Max(1, size.Height / 2)));
        }
    }

    public Size32 Size { get; }

    /// <summary>Gets the colors of a part of the image.</summary>
    /// <param name="source">
    /// The pixels that the filter can read. For a pattern these make a tile, which is stretched to the nearest whole pixels.
    /// </param>
    /// <param name="filter">The filter.</param>
    /// <param name="toImage">Moves a pixel of the target to the image.</param>
    /// <param name="columns">What is at the left and at the right.</param>
    /// <param name="rows">What is above and below.</param>
    /// <param name="isRounded">Whether places are rounded to 1/256 of a pixel before four pixels are mixed, or exact.</param>
    /// <param name="isPattern">Whether the source is a tile, also when both axes clamp.</param>
    /// <returns>The color at a place of the target.</returns>
    public Func<PointF64, Vector4D> GetReader(RectF64 source, ImageFilter filter, Matrix3x2F64 toImage, ImageTile columns = ImageTile.Clamp, ImageTile rows = ImageTile.Clamp, bool isRounded = false, bool isPattern = false)
    {
        var reader = GetFilteredReader(source, filter, toImage, columns, rows, isRounded, isPattern);
        return !_isDisplayP3 ? reader : target =>
        {
            var color = reader(target);
            var light = ColorReference.FromDisplayP3(color.X, color.Y, color.Z);
            return new(light[0], light[1], light[2], color.W);
        };
    }

    private Func<PointF64, Vector4D> GetFilteredReader(RectF64 source, ImageFilter filter, Matrix3x2F64 toImage, ImageTile columns, ImageTile rows, bool isRounded, bool hasTiles)
    {
        if (hasTiles)
        {
            var (left, right) = GetWhole(source.Left, source.Right, Size.Width);
            var (top, bottom) = GetWhole(source.Top, source.Bottom, Size.Height);
            toImage *= Matrix3x2F64.CreateFromRects(source, new(left, top, right, bottom));
            source = new(left, top, right, bottom);
            if ((right - left, bottom - top) != (Size.Width, Size.Height))
            {
                // The part is an image of its own, so nothing of the others is in its levels.
                var part = new Vector4D[(right - left) * (bottom - top)];
                for (var i = 0; i < part.Length; i++)
                {
                    part[i] = _levels[0].Pixels[(top + i / (right - left)) * Size.Width + left + i % (right - left)];
                }
                var image = new ExactImage(part, new(right - left, bottom - top), _isFloat, _isDisplayP3);
                return image.GetFilteredReader(new(PointF64.Zero, image.Size), filter, toImage * Matrix3x2F64.CreateTranslation(-left, -top), columns, rows, isRounded, hasTiles);
            }
        }

        // As CSS says it, for each direction of the image alone: each pixel is first repeated as many times as it fits best into the pixels of the target.
        var (sizeX, sizeY) = (Math.Sqrt(toImage.M11 * toImage.M11 + toImage.M21 * toImage.M21), Math.Sqrt(toImage.M12 * toImage.M12 + toImage.M22 * toImage.M22));
        var (multipleX, multipleY) = filter == ImageFilter.Pixelated ? (GetMultiple(sizeX), GetMultiple(sizeY)) : (1, 1);
        var scale = filter == ImageFilter.Pixelated ? Math.Max(sizeX, sizeY)
            : Math.Max(Math.Sqrt(toImage.M11 * toImage.M11 + toImage.M12 * toImage.M12), Math.Sqrt(toImage.M21 * toImage.M21 + toImage.M22 * toImage.M22));
        var isSmaller = scale > 1.000001;

        // The pixels of each level that show nothing outside of the part.
        var readable = new List<(int Left, int Top, int Right, int Bottom)>();
        for (var i = 0; i < _levels.Count; i++)
        {
            var size = _levels[i].Size;
            var (left, right) = i == 0 ? GetFirst(source.Left, source.Right, size.Width) : GetNext(readable[^1].Left, readable[^1].Right, _levels[i - 1].Size.Width, size.Width);
            var (top, bottom) = i == 0 ? GetFirst(source.Top, source.Bottom, size.Height) : GetNext(readable[^1].Top, readable[^1].Bottom, _levels[i - 1].Size.Height, size.Height);
            if (left >= right || top >= bottom)
            {
                break;
            }
            readable.Add((left, top, right, bottom));
        }

        if (filter == ImageFilter.Nearest)
        {
            // A place between two pixels belongs to the second one, also if a number is not exact.
            return target =>
            {
                var place = toImage.Transform(target);
                return ReadPixel(0, (int)Math.Floor(place.X + 1.0 / 1024), (int)Math.Floor(place.Y + 1.0 / 1024));
            };
        }
        if (filter == ImageFilter.Cubic && !isSmaller)
        {
            return target => ReadCubic(toImage.Transform(target));
        }
        // The level whose pixels are 1.4 times as fine as the ones of the target
        var wanted = isSmaller && filter != ImageFilter.Linear && (multipleX, multipleY) == (1, 1) ? Math.Clamp(Math.Log2(scale) - 0.5, 0, readable.Count - 1) : 0;
        var level = (int)wanted;
        return target =>
        {
            var place = toImage.Transform(target);
            var color = ReadLinear(level, place);
            return wanted > level ? color * (1 - (wanted - level)) + ReadLinear(level + 1, place) * (wanted - level) : color;
        };

        Vector4D ReadLinear(int level, PointF64 place)
        {
            var size = _levels[level].Size;
            double x = place.X * size.Width / Size.Width, y = place.Y * size.Height / Size.Height;
            if (hasTiles)
            {
                // The pixels of each level that are inside of the tile are the whole tile.
                var (all, inside) = (readable[0], readable[level]);
                x = inside.Left + (place.X - all.Left) * (inside.Right - inside.Left) / (all.Right - all.Left);
                y = inside.Top + (place.Y - all.Top) * (inside.Bottom - inside.Top) / (all.Bottom - all.Top);
            }
            (x, y) = (Round(x * multipleX) - 0.5, Round(y * multipleY) - 0.5);
            var (left, top) = ((int)Math.Floor(x), (int)Math.Floor(y));
            var (right, bottom) = (x - left, y - top);
            return Read(left, top) * ((1 - right) * (1 - bottom)) + Read(left + 1, top) * (right * (1 - bottom)) + Read(left, top + 1) * ((1 - right) * bottom) + Read(left + 1, top + 1) * (right * bottom);

            Vector4D Read(int column, int row) => ReadPixel(level, (int)Math.Floor((double)column / multipleX), (int)Math.Floor((double)row / multipleY));
        }

        double Round(double place) => isRounded ? Math.Floor(place * 256 + 0.5) / 256 : place;

        Vector4D ReadCubic(PointF64 place)
        {
            var (x, y) = (place.X - 0.5, place.Y - 0.5);
            var color = default(Vector4D);
            for (var row = (int)Math.Floor(y) - 1; row <= Math.Floor(y) + 2; row++)
            {
                for (var column = (int)Math.Floor(x) - 1; column <= Math.Floor(x) + 2; column++)
                {
                    color += ReadPixel(0, column, row) * (GetShare(x - column) * GetShare(y - row));
                }
            }
            var alpha = Math.Clamp(color.W, 0, 1);
            return _isFloat ? color with { W = alpha } : new(Math.Clamp(color.X, 0, alpha), Math.Clamp(color.Y, 0, alpha), Math.Clamp(color.Z, 0, alpha), alpha);

            // Catmull and Rom
            static double GetShare(double distance) => Math.Abs(distance) switch
            {
                < 1 and var d => 1.5 * d * d * d - 2.5 * d * d + 1,
                < 2 and var d => -0.5 * d * d * d + 2.5 * d * d - 4 * d + 2,
                _ => 0,
            };
        }

        Vector4D ReadPixel(int level, int x, int y)
        {
            var (size, pixels) = _levels[level];
            var (left, top, right, bottom) = readable[level];
            var (column, row) = (Tile(x, left, right, columns), Tile(y, top, bottom, rows));
            return column < 0 || row < 0 ? default : pixels[row * size.Width + column];
        }

        static int Tile(int index, int first, int end, ImageTile tile)
        {
            var (size, inside) = (end - first, index - first);
            switch (tile)
            {
                case ImageTile.None:
                    return index >= first && index < end ? index : -1;
                case ImageTile.Repeat:
                    return first + ((inside % size) + size) % size;
                case ImageTile.Mirror:
                    inside = ((inside % (2 * size)) + 2 * size) % (2 * size);
                    return first + (inside < size ? inside : 2 * size - 1 - inside);
                default:
                    return Math.Clamp(index, first, end - 1);
            }
        }

        // All pixels of which at least a half is in the part, or else the one with the largest share
        static (int First, int End) GetWhole(double from, double to, int size)
        {
            var (first, end) = (Math.Clamp((int)Math.Floor(from + 0.5), 0, size), Math.Clamp((int)Math.Floor(to + 0.5), 0, size));
            var most = Enumerable.Range(0, size).MaxBy(i => Math.Min(i + 1, to) - Math.Max(i, from));
            return first < end ? (first, end) : (most, most + 1);
        }

        // From how many pixels of the image are in one of the target
        static int GetMultiple(double size) => Math.Max(1, (int)Math.Floor(1 / size + 0.5));

        // The pixels that a part touches, or the nearest one of the image.
        static (int First, int End) GetFirst(double from, double to, int size)
        {
            var pixels = Enumerable.Range(0, size).Where(i => i + 1 > from && i < to).ToArray();
            return pixels.Length > 0 ? (pixels[0], pixels[^1] + 1) : from < 0 ? (0, 1) : (size - 1, size);
        }

        static (int First, int End) GetNext(int from, int to, int size, int nextSize)
        {
            var scale = (double)size / nextSize;
            var pixels = Enumerable.Range(0, nextSize).Where(i => i * scale > from - 1e-9 && (i + 1) * scale < to + 1e-9).ToArray();
            return pixels.Length > 0 ? (pixels[0], pixels[^1] + 1) : (0, 0);
        }
    }

    /// <summary>Gets the colors in linear light, multiplied by their alpha, with the primaries of their format: this is what a texture has.</summary>
    public static Vector4D[] ReadExact(Bitmap bitmap) => ReadExact(bitmap, false);

    private static Vector4D[] ReadExact(Bitmap bitmap, bool useDeviceTexels)
    {
        var result = new Vector4D[bitmap.Width * bitmap.Height];
        for (var i = 0; i < result.Length; i++)
        {
            var pixel = bitmap.Pixels.Slice(i * bitmap.Format.BytesPerPixel, bitmap.Format.BytesPerPixel);
            var color = bitmap.Format switch
            {
                BitmapFormat.Rgba8Srgb or BitmapFormat.Rgba8DisplayP3 => new Vector4D(Light(pixel[0], pixel[3]), Light(pixel[1], pixel[3]), Light(pixel[2], pixel[3]), pixel[3] / 255.0),
                BitmapFormat.Bgra8Srgb => new(Light(pixel[2], pixel[3]), Light(pixel[1], pixel[3]), Light(pixel[0], pixel[3]), pixel[3] / 255.0),
                BitmapFormat.Gray8Srgb => new(Light(pixel[0], 255), Light(pixel[0], 255), Light(pixel[0], 255), 1),
                BitmapFormat.Rgb10Srgb => ReadRgb10(MemoryMarshal.Read<uint>(pixel)),
                _ => ReadF16(MemoryMarshal.Cast<byte, Half>(pixel)),
            };
            var alpha = bitmap.Alpha == BitmapAlpha.Opaque ? 1 : color.W;
            var multiply = bitmap.Alpha == BitmapAlpha.Straight || bitmap.Alpha == BitmapAlpha.PremultipliedEncoded && !bitmap.Format.IsLinear;
            var scale = multiply && !useDeviceTexels ? alpha : 1;
            result[i] = new(color.X * scale, color.Y * scale, color.Z * scale, alpha);
        }
        return result;

        // Of a number that is multiplied by the alpha, the light without it
        double Light(byte number, byte alpha)
            => useDeviceTexels ? SrgbTexture.Read(number, alpha, bitmap.Alpha)
                : bitmap.Alpha != BitmapAlpha.PremultipliedEncoded ? Decode(number / 255.0) : alpha == 0 ? 0 : Decode(Math.Min(1, number / (double)alpha));

        static Vector4D ReadRgb10(uint bits) => new(Decode((bits & 1023) / 1023.0), Decode((bits >> 10 & 1023) / 1023.0), Decode((bits >> 20 & 1023) / 1023.0), 1);

        static Vector4D ReadF16(ReadOnlySpan<Half> values) => new(Clean(values[0]), Clean(values[1]), Clean(values[2]), Math.Clamp(Clean(values[3]), 0, 1));

        static double Clean(Half value) => Half.IsNaN(value) ? 0 : Math.Clamp((double)value, -65504, 65504);
    }

    /// <summary>Gets the next level: the mean of the area that each pixel covers.</summary>
    public static Vector4D[] Reduce(Vector4D[] pixels, Size32 size)
    {
        var next = new Size32(Math.Max(1, size.Width / 2), Math.Max(1, size.Height / 2));
        var result = new Vector4D[next.Width * next.Height];
        var (scaleX, scaleY) = ((double)size.Width / next.Width, (double)size.Height / next.Height);
        for (var i = 0; i < result.Length; i++)
        {
            var (top, left) = (i / next.Width * scaleY, i % next.Width * scaleX);
            var sum = default(Vector4D);
            for (var y = (int)top; y < Math.Min(size.Height, top + scaleY); y++)
            {
                for (var x = (int)left; x < Math.Min(size.Width, left + scaleX); x++)
                {
                    var share = (Math.Min(x + 1, left + scaleX) - Math.Max(x, left)) * (Math.Min(y + 1, top + scaleY) - Math.Max(y, top)) / (scaleX * scaleY);
                    var pixel = pixels[y * size.Width + x];
                    sum = new(sum.X + pixel.X * share, sum.Y + pixel.Y * share, sum.Z + pixel.Z * share, sum.W + pixel.W * share);
                }
            }
            result[i] = sum;
        }
        return result;
    }

    public static double Decode(double value) => value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);

    public static double Encode(double value) => value <= 0.0031308 ? value * 12.92 : 1.055 * Math.Pow(value, 1 / 2.4) - 0.055;
}
