// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>
/// What a picture with a limit leaves of everything that a frame has, for <see cref="PictureRecorder.Draw(Picture, long, in Matrix3x2F64)"/>. So what comes after it
/// is drawn as always, also if the picture uses up all commands, layers or edges that a frame can have.
/// </summary>
/// <remarks>
/// A picture gets all but an eighth of what is left where it begins. Of two of them after each other, or in each other, the second one gets all but an eighth of what
/// the first one has left. Other pictures share all that there is, and do not ask. Only edges are counted when all pictures are known, and there, all pictures in one
/// with a limit share its part. The second one after another and all later ones share a part too, so many small pictures do not use up what is left for others.
/// </remarks>
internal static class PictureReserve
{
    private const int Shift = 3;
    private const int MaxShift = 2 * Shift;

    /// <summary>Takes the part for others from what is left of something, before the picture. Add it again after the picture.</summary>
    /// <param name="left">How much there is.</param>
    public static int Take(ref int left)
    {
        var reserve = Math.Max(left, 0) >> Shift;
        left -= reserve;
        return reserve;
    }

    /// <inheritdoc cref="Take(ref int)" />
    public static long Take(ref long left)
    {
        var reserve = Math.Max(left, 0) >> Shift;
        left -= reserve;
        return reserve;
    }

    /// <summary>Gets how many things a list can have at the end of a picture.</summary>
    /// <param name="max">How many it can have after it.</param>
    /// <param name="count">How many it has where the picture begins.</param>
    public static int GetMax(int max, int count) => max - (Math.Max(max - count, 0) >> Shift);

    /// <inheritdoc cref="GetMax(int, int)" />
    public static long GetMax(long max, long count) => max - (Math.Max(max - count, 0) >> Shift);

    /// <summary>Gets how much all pictures with a limit can have together, if nobody knows yet how much each needs.</summary>
    /// <param name="max">How much there is for the frame.</param>
    /// <param name="number">The number of the outermost picture with a limit, starting with 1, or 0 for what is in none.</param>
    public static long GetMaxOf(long max, int number) => number == 0 ? max : max - (max >> (number == 1 ? Shift : MaxShift));
}
