// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

public sealed partial class PictureRecorder
{
    /// <summary>
    /// Gets whether another recorder holds the same recording, so that both draw the same. Use it to keep a picture, and what was made from it, when a part was
    /// recorded again and nothing in it has changed.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This is made for two recordings of the same code: the same calls with the same values give <see langword="true"/>. Two recordings that look the same can
    /// still give <see langword="false"/> when their calls are different, such as two rectangles in the place of one.
    /// </para>
    /// <para>
    /// Paths and glyphs that a recorder has copied are compared by their values, and marks by their numbers and places. Every other object has to be the same one:
    /// an image, a gradient, a <see cref="GeometryPath"/>, a <see cref="GlyphRun"/>, a <see cref="Picture"/>. An image whose pixels change counts as the same.
    /// </para>
    /// <para>What is still open counts as if it ended now, as for <see cref="Draw(PictureRecorder)"/>. This is far faster than recording, and allocates nothing.</para>
    /// </remarks>
    /// <param name="other">The other recorder. Neither of the two changes.</param>
    /// <returns><see langword="true"/> if both recordings are the same.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="other"/> is null.</exception>
    public bool HasSameContent(PictureRecorder other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return ReferenceEquals(this, other) || HasSameLists(WithoutOpenScopes(this), WithoutOpenScopes(other));

        static PictureRecorder WithoutOpenScopes(PictureRecorder recorder)
            => recorder._openLayers.Count > 0 || recorder._marks is { HasOpen: true } ? recorder.GetEnded(withMarks: true) : recorder;
    }

    // The same calls fill the lists in the same way, so the indices in them are compared like values. The numbers come first: what has moved differs there.
    private static bool HasSameLists(PictureRecorder first, PictureRecorder second)
        => first._commands.Count == second._commands.Count && first._bounds == second._bounds && first._effects == second._effects
            && PictureLayers.HasSameBits(first._numbers.AsSpan(), second._numbers.AsSpan())
            && PictureLayers.HasSameBits(first._commands.AsSpan(), second._commands.AsSpan())
            && PictureLayers.HasSameBits(first._transforms.AsSpan(), second._transforms.AsSpan())
            && PictureClip.AreSame(first._clips.AsSpan(), second._clips.AsSpan())
            && HasSameObjects(first._objects.AsSpan(), second._objects.AsSpan())
            && first._strokes.AsSpan().SequenceEqual(second._strokes.AsSpan())
            && first._layers.HasSameContent(second._layers)
            && PictureMarks.HasSameContent(first._marks, second._marks);

    // An object can have an equality of its own.
    private static bool HasSameObjects(ReadOnlySpan<object> first, ReadOnlySpan<object> second)
    {
        if (first.Length != second.Length)
        {
            return false;
        }
        for (var i = 0; i < first.Length; i++)
        {
            if (!ReferenceEquals(first[i], second[i]))
            {
                return false;
            }
        }
        return true;
    }
}
