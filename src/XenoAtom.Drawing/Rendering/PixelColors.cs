// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>The colors of four pixels of a cell that are below each other, as <see cref="TileBlendKernels"/> has them.</summary>
internal struct PixelColors(Vector128<float> red, Vector128<float> green, Vector128<float> blue, Vector128<float> alpha)
{
    private const int TileSize = TileBuilder.TileSize;

    public Vector128<float> Red = red;
    public Vector128<float> Green = green;
    public Vector128<float> Blue = blue;
    public Vector128<float> Alpha = alpha;

    public PixelColors(Vector4 color) : this(Vector128.Create(color.X), Vector128.Create(color.Y), Vector128.Create(color.Z), Vector128.Create(color.W))
    {
    }

    /// <summary>Loads the pixels that begin at an index of a cell.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static PixelColors Load(ref float pixels, nuint index)
        => new(Vector128.LoadUnsafe(ref pixels, index), Vector128.LoadUnsafe(ref pixels, index + TileSize), Vector128.LoadUnsafe(ref pixels, index + 2 * TileSize),
            Vector128.LoadUnsafe(ref pixels, index + 3 * TileSize));

    /// <summary>Multiplies all numbers of each pixel by a factor.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static PixelColors operator *(in PixelColors colors, Vector128<float> factor)
        => new(colors.Red * factor, colors.Green * factor, colors.Blue * factor, colors.Alpha * factor);

    /// <summary>Adds all numbers of each pixel.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static PixelColors operator +(in PixelColors left, in PixelColors right)
        => new(left.Red + right.Red, left.Green + right.Green, left.Blue + right.Blue, left.Alpha + right.Alpha);

    /// <summary>Gets the colors between two others.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static PixelColors Mix(in PixelColors from, in PixelColors to, Vector128<float> amount)
    {
        var rest = Vector128<float>.One - amount;
        return new(from.Red * rest + to.Red * amount, from.Green * rest + to.Green * amount, from.Blue * rest + to.Blue * amount, from.Alpha * rest + to.Alpha * amount);
    }

    /// <summary>Gets the left colors where the bits of a condition are set, and the right ones elsewhere.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static PixelColors Select(Vector128<float> condition, in PixelColors left, in PixelColors right)
        => new(Vector128.ConditionalSelect(condition, left.Red, right.Red), Vector128.ConditionalSelect(condition, left.Green, right.Green),
            Vector128.ConditionalSelect(condition, left.Blue, right.Blue), Vector128.ConditionalSelect(condition, left.Alpha, right.Alpha));

    /// <summary>Gets the colors of four pixels, each with its red, green, blue and alpha.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static PixelColors FromPixels(Vector4 first, Vector4 second, Vector4 third, Vector4 fourth)
    {
        var (red, green, blue, alpha) = (first.AsVector128(), second.AsVector128(), third.AsVector128(), fourth.AsVector128());
        Vector128Helper.Transpose(ref red, ref green, ref blue, ref alpha);
        return new(red, green, blue, alpha);
    }

    /// <summary>Writes the four pixels, each with its red, green, blue and alpha.</summary>
    /// <param name="first">Gets the first one. The others follow.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly void CopyTo(ref Vector4 first)
    {
        var (red, green, blue, alpha) = (Red, Green, Blue, Alpha);
        Vector128Helper.Transpose(ref red, ref green, ref blue, ref alpha);
        (first, Unsafe.Add(ref first, 1), Unsafe.Add(ref first, 2), Unsafe.Add(ref first, 3)) = (red.AsVector4(), green.AsVector4(), blue.AsVector4(), alpha.AsVector4());
    }

    /// <summary>Gives the pixels whose bits are not set only zeros.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Keep(Vector128<float> mask)
    {
        Red &= mask;
        Green &= mask;
        Blue &= mask;
        Alpha &= mask;
    }

    /// <summary>Stores the pixels at an index of a cell.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly void Store(ref float pixels, nuint index)
    {
        Red.StoreUnsafe(ref pixels, index);
        Green.StoreUnsafe(ref pixels, index + TileSize);
        Blue.StoreUnsafe(ref pixels, index + 2 * TileSize);
        Alpha.StoreUnsafe(ref pixels, index + 3 * TileSize);
    }
}
