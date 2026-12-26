using System.Numerics;
using System.Runtime.InteropServices;

namespace XenoAtom.Drawing.Testing;

/// <summary>A blur as it should be: a convolution with <see cref="double"/>.</summary>
public static class BlurReference
{
    /// <summary>Blurs a part of a picture.</summary>
    /// <param name="pixels">The pixels of the picture, row by row.</param>
    /// <param name="stride">How many pixels a row has.</param>
    /// <param name="area">The pixels that the blur can see.</param>
    /// <param name="visible">The pixels to compute. They are in the area.</param>
    /// <param name="deviation">The standard deviations from left to right and from top to bottom.</param>
    /// <param name="edges">What the blur sees outside of the area.</param>
    public static Vector4D[] Blur(Vector4[] pixels, int stride, Rect32 area, Rect32 visible, SizeF64 deviation, ImageTile edges)
    {
        var (kernelX, kernelY) = (CreateKernel(deviation.Width), CreateKernel(deviation.Height));
        var rows = new Vector4D[visible.Width * area.Height];
        for (var y = 0; y < area.Height; y++)
        {
            for (var x = 0; x < visible.Width; x++)
            {
                var sum = default(Vector4D);
                for (var i = 0; i < kernelX.Length; i++)
                {
                    if (TryGetPlace(visible.Left + x + i - kernelX.Length / 2, area.Left, area.Right, edges, out var column))
                    {
                        sum += (Vector4D)pixels[(area.Top + y) * stride + column] * kernelX[i];
                    }
                }
                rows[y * visible.Width + x] = sum;
            }
        }
        var result = new Vector4D[visible.Width * visible.Height];
        for (var y = 0; y < visible.Height; y++)
        {
            for (var i = 0; i < kernelY.Length; i++)
            {
                if (!TryGetPlace(visible.Top + y + i - kernelY.Length / 2, area.Top, area.Bottom, edges, out var row))
                {
                    continue;
                }
                for (var x = 0; x < visible.Width; x++)
                {
                    result[y * visible.Width + x] += rows[(row - area.Top) * visible.Width + x] * kernelY[i];
                }
            }
        }
        return result;
    }

    /// <summary>Creates the weights of a blur that is an ellipse, which can lie across the pixels. The weight in the middle is the one of the pixel itself.</summary>
    /// <param name="deviation">The standard deviation of a round blur.</param>
    /// <param name="matrix">Makes an ellipse of it.</param>
    public static double[,] CreateKernel(double deviation, in Matrix3x2F64 matrix)
    {
        var variance = deviation * deviation;
        var (varianceX, varianceY) = (variance * (matrix.M11 * matrix.M11 + matrix.M21 * matrix.M21), variance * (matrix.M12 * matrix.M12 + matrix.M22 * matrix.M22));
        var covariance = variance * (matrix.M11 * matrix.M12 + matrix.M21 * matrix.M22);
        var (reachX, reachY) = ((int)Math.Ceiling(5 * Math.Sqrt(varianceX)), (int)Math.Ceiling(5 * Math.Sqrt(varianceY)));
        var kernel = new double[2 * reachY + 1, 2 * reachX + 1];

        // As in one direction: the points of a small curve have other variances than the curve, so this looks for the curve whose points have the right ones.
        var (x, y, both) = (varianceX, varianceY, covariance);
        for (var i = 0; ; i++)
        {
            var (sum, sumX, sumY, sumBoth, determinant) = (0.0, 0.0, 0.0, 0.0, x * y - both * both);
            for (var row = -reachY; row <= reachY; row++)
            {
                for (var column = -reachX; column <= reachX; column++)
                {
                    var weight = Math.Exp(-0.5 * (y * column * column - 2 * both * row * column + x * row * row) / determinant);
                    kernel[row + reachY, column + reachX] = weight;
                    (sum, sumX, sumY, sumBoth) = (sum + weight, sumX + weight * column * column, sumY + weight * row * row, sumBoth + weight * row * column);
                }
            }
            var (nextX, nextY, nextBoth) = (x + varianceX - sumX / sum, y + varianceY - sumY / sum, both + covariance - sumBoth / sum);
            if (i == 20 || nextX * nextY - nextBoth * nextBoth < 0.01 * Math.Max(nextX, nextY)) // With less, it is a line, and no curve has these points
            {
                foreach (ref var weight in MemoryMarshal.CreateSpan(ref kernel[0, 0], kernel.Length))
                {
                    weight /= sum;
                }
                return kernel;
            }
            (x, y, both) = (nextX, nextY, nextBoth);
        }
    }

    /// <summary>Gets one pixel of a blurred picture.</summary>
    /// <param name="pixels">The pixels of the picture, row by row.</param>
    /// <param name="stride">How many pixels a row has.</param>
    /// <param name="area">The pixels that the blur can see.</param>
    /// <param name="x">The pixel.</param>
    /// <param name="y"><inheritdoc cref="GetPixel" path="/param[@name='x']"/></param>
    /// <param name="kernel">The weights of <see cref="CreateKernel(double, in Matrix3x2F64)"/>.</param>
    /// <param name="edges">What the blur sees outside of the area.</param>
    public static Vector4D GetPixel(Vector4[] pixels, int stride, Rect32 area, int x, int y, double[,] kernel, ImageTile edges)
    {
        var (height, width) = (kernel.GetLength(0), kernel.GetLength(1));
        var sum = default(Vector4D);
        for (var i = 0; i < height; i++)
        {
            if (!TryGetPlace(y + i - height / 2, area.Top, area.Bottom, edges, out var row))
            {
                continue;
            }
            for (var j = 0; j < width; j++)
            {
                if (TryGetPlace(x + j - width / 2, area.Left, area.Right, edges, out var column))
                {
                    sum += (Vector4D)pixels[row * stride + column] * kernel[i, j];
                }
            }
        }
        return sum;
    }

    /// <summary>Finds the pixel of an area that stands for one that can be outside of it.</summary>
    /// <param name="place">The column or the row.</param>
    /// <param name="start">The first one of the area.</param>
    /// <param name="end">The one after the last one of the area.</param>
    /// <param name="edges">What is outside of the area.</param>
    /// <param name="inside">The column or the row in the area.</param>
    /// <returns><c>false</c> if there is nothing.</returns>
    public static bool TryGetPlace(int place, int start, int end, ImageTile edges, out int inside)
    {
        var length = end - start;
        inside = place;
        if (length <= 0 || (edges == ImageTile.None && (place < start || place >= end)))
        {
            return false;
        }
        var turn = place - start - 2 * length * (int)Math.Floor((place - start) / (2.0 * length)); // From 0 to twice the length
        inside = edges switch
        {
            ImageTile.Repeat => start + turn % length,
            ImageTile.Mirror => start + (turn < length ? turn : 2 * length - 1 - turn),
            _ => Math.Clamp(place, start, end - 1),
        };
        return true;
    }

    // Points of a normal distribution that has this deviation as a sum: the points of a narrow one have less than the curve.
    private static double[] CreateKernel(double deviation)
    {
        var reach = (int)Math.Ceiling(5 * deviation);
        var kernel = new double[2 * reach + 1];
        var (low, high) = (0.05, 4 * deviation + 1);
        for (var i = 0; i < 50; i++)
        {
            var middle = (low + high) / 2;
            var (sum, variance) = (0.0, 0.0);
            for (var j = -reach; j <= reach; j++)
            {
                kernel[j + reach] = Math.Exp(-0.5 * j * j / (middle * middle));
                (sum, variance) = (sum + kernel[j + reach], variance + kernel[j + reach] * j * j);
            }
            for (var j = 0; j < kernel.Length; j++)
            {
                kernel[j] /= sum;
            }
            (low, high) = variance / sum < deviation * deviation ? (middle, high) : (low, middle);
        }
        return kernel;
    }
}
