using System.Numerics;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>A blur as it should be: a convolution with <see cref="double"/>.</summary>
internal static class BlurReference
{
    /// <summary>Blurs a part of a picture.</summary>
    /// <param name="pixels">The pixels of the picture, row by row.</param>
    /// <param name="stride">How many pixels a row has.</param>
    /// <param name="area">The pixels that the blur can see.</param>
    /// <param name="visible">The pixels to compute. They are in the area.</param>
    /// <param name="deviation">The standard deviations from left to right and from top to bottom.</param>
    /// <param name="repeatsEdge">Whether the pixels at the edge of the area go on beyond it. Otherwise, there is nothing.</param>
    public static Vector4D[] Blur(Vector4[] pixels, int stride, Rect32 area, Rect32 visible, SizeF64 deviation, bool repeatsEdge)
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
                    var column = visible.Left + x + i - kernelX.Length / 2;
                    if (repeatsEdge || (column >= area.Left && column < area.Right))
                    {
                        sum += (Vector4D)pixels[(area.Top + y) * stride + Math.Clamp(column, area.Left, area.Right - 1)] * kernelX[i];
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
                var row = visible.Top + y + i - kernelY.Length / 2;
                if (!repeatsEdge && (row < area.Top || row >= area.Bottom))
                {
                    continue;
                }
                row = Math.Clamp(row, area.Top, area.Bottom - 1) - area.Top;
                for (var x = 0; x < visible.Width; x++)
                {
                    result[y * visible.Width + x] += rows[row * visible.Width + x] * kernelY[i];
                }
            }
        }
        return result;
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
