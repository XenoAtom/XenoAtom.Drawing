// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Testing.Filters;

/// <summary>
/// The noise of <c>feTurbulence</c>, after the program in section 9.21 of Filter Effects Level 1, with the same order of its random numbers. As in browsers, a
/// direction that is longer than 1 counts too.
/// </summary>
public sealed class NoiseReference
{
    private const int Size = 256;
    private const int Origin = 4096; // So that a point with small negative numbers has a cell above 0

    private readonly int[] _cells = new int[2 * Size + 2];
    private readonly (double X, double Y)[,] _slopes = new (double, double)[4, 2 * Size + 2];

    /// <summary>Creates the tables of a seed.</summary>
    /// <param name="seed">The seed. Its fraction does not count.</param>
    public NoiseReference(double seed)
    {
        var random = (long)seed;
        random = random <= 0 ? -(random % (int.MaxValue - 1)) + 1 : Math.Min(random, int.MaxValue - 1);
        for (var channel = 0; channel < 4; channel++)
        {
            for (var i = 0; i < Size; i++)
            {
                double x, y;
                do
                {
                    x = GetNumber();
                    y = GetNumber();
                }
                while (x == 0 && y == 0);
                var length = Math.Sqrt(x * x + y * y);
                _slopes[channel, i] = (x / length, y / length);
                _cells[i] = i;
            }
        }
        for (var i = Size - 1; i > 0; i--)
        {
            random = GetNext(random);
            var other = (int)(random % Size);
            (_cells[i], _cells[other]) = (_cells[other], _cells[i]);
        }
        for (var i = 0; i < Size + 2; i++)
        {
            _cells[Size + i] = _cells[i];
            for (var channel = 0; channel < 4; channel++)
            {
                _slopes[channel, Size + i] = _slopes[channel, i];
            }
        }

        double GetNumber()
        {
            random = GetNext(random);
            return (double)(random % (2 * Size) - Size) / Size;
        }
    }

    /// <summary>Gets the number after another one, both from 1 to 2³¹ − 2.</summary>
    public static long GetNext(long number) => number * 16807 % int.MaxValue;

    /// <summary>Gets a color, which is not multiplied by its alpha.</summary>
    /// <param name="x">The place, in the units of the filter.</param>
    /// <param name="y"><inheritdoc cref="GetColor" path="/param[@name='x']"/></param>
    /// <param name="frequency">How many cells a unit has.</param>
    /// <param name="octaves">How many noises are added, each with twice the frequency and half the strength of the one before.</param>
    /// <param name="isFractal">Whether it is <c>fractalNoise</c>, and not <c>turbulence</c>.</param>
    /// <param name="tile">The region of the step, if its opposite edges fit together.</param>
    public Vector4D GetColor(double x, double y, SizeF64 frequency, int octaves, bool isFractal, RectF64? tile)
    {
        return new(GetNumber(0), GetNumber(1), GetNumber(2), GetNumber(3));

        double GetNumber(int channel)
        {
            var sum = GetSum(channel, x, y, frequency, octaves, isFractal, tile);
            return Math.Clamp(isFractal ? (sum + 1) / 2 : sum, 0, 1);
        }
    }

    private double GetSum(int channel, double x, double y, SizeF64 frequency, int octaves, bool isFractal, RectF64? tile)
    {
        var (width, height, wrapX, wrapY) = (0, 0, 0, 0);
        if (tile is { } area)
        {
            frequency = new(FitFrequency(frequency.Width, area.Width), FitFrequency(frequency.Height, area.Height));
            (width, height) = ((int)(area.Width * frequency.Width + 0.5), (int)(area.Height * frequency.Height + 0.5));
            (wrapX, wrapY) = ((int)(area.Left * frequency.Width + Origin + width), (int)(area.Top * frequency.Height + Origin + height));
        }
        (x, y) = (x * frequency.Width, y * frequency.Height);
        var (sum, strength) = (0.0, 1.0);
        for (var i = 0; i < octaves; i++)
        {
            var noise = GetNoise(channel, x, y, tile is not null, width, height, wrapX, wrapY);
            sum += (isFractal ? noise : Math.Abs(noise)) * strength;
            (x, y, strength) = (2 * x, 2 * y, strength / 2);
            (width, height, wrapX, wrapY) = (2 * width, 2 * height, 2 * wrapX - Origin, 2 * wrapY - Origin);
        }
        return sum;
    }

    // The next frequency that has whole cells in the tile, where next is the smaller ratio.
    private static double FitFrequency(double frequency, double length)
    {
        if (frequency == 0)
        {
            return 0;
        }
        var (low, high) = (Math.Floor(length * frequency) / length, Math.Ceiling(length * frequency) / length);
        return frequency / low < high / frequency ? low : high;
    }

    private double GetNoise(int channel, double x, double y, bool hasTile, int width, int height, int wrapX, int wrapY)
    {
        (x, y) = (x + Origin, y + Origin);
        var (left, top) = ((int)x, (int)y);
        var (right, bottom) = (left + 1, top + 1);
        var (fromLeft, fromTop) = (x - left, y - top);
        if (hasTile)
        {
            (left, right) = (left >= wrapX ? left - width : left, right >= wrapX ? right - width : right);
            (top, bottom) = (top >= wrapY ? top - height : top, bottom >= wrapY ? bottom - height : bottom);
        }
        (left, right, top, bottom) = (left & (Size - 1), right & (Size - 1), top & (Size - 1), bottom & (Size - 1));

        var (shareX, shareY) = (GetShare(fromLeft), GetShare(fromTop));
        var above = double.Lerp(GetHeight(left, top, fromLeft, fromTop), GetHeight(right, top, fromLeft - 1, fromTop), shareX);
        var below = double.Lerp(GetHeight(left, bottom, fromLeft, fromTop - 1), GetHeight(right, bottom, fromLeft - 1, fromTop - 1), shareX);
        return double.Lerp(above, below, shareY);

        static double GetShare(double distance) => distance * distance * (3 - 2 * distance);

        double GetHeight(int column, int row, double distanceX, double distanceY)
        {
            var slope = _slopes[channel, _cells[_cells[column] + row]];
            return distanceX * slope.X + distanceY * slope.Y;
        }
    }
}
