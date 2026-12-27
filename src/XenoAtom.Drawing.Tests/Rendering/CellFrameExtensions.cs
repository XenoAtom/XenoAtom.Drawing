namespace XenoAtom.Drawing.Tests.Rendering;

/// <summary>Builds a <see cref="CellFrame"/> alone, without a renderer.</summary>
internal static class CellFrameExtensions
{
    /// <summary>Builds a part of a frame, as <see cref="CellFrame.TryBuild"/> says. Its blurred backdrops have no picture.</summary>
    public static bool TryBuildCells(this CellFrame frame, in PictureContent content, in Matrix3x2F64 transform, Rect32 view, Rect32 visible, bool isEncoded, bool isClipped, int ditheredBits, TextOptions text, bool isLimited)
        => frame.TryBuild(content, CellFrameOptions.Create(transform, visible, isEncoded ? BlendSpace.EncodedSrgb : BlendSpace.Linear, isClipped, ditheredBits, text), view, isLimited);

    /// <summary>Gets whether a picture needs more than the limits, so that a renderer must divide it. Otherwise, a test with these limits shows nothing.</summary>
    public static bool AreReached(this CellLimits limits, in PictureContent content, in Matrix3x2F64 transform, Size32 size)
    {
        var options = CellFrameOptions.Create(transform, new(Point32.Zero, size), BlendSpace.Linear, isClipped: true, ditheredBits: 8, default);

        // Nothing is left out if there are too many entries in a row of cells. The row has two parts then, and each of them needs shorter lists.
        return !TryDraw(limits, content, options, out var rowSize) || (TryDraw(CellLimits.Default, content, options, out var neededSize) && rowSize < neededSize);
    }

    // Draws all pixels at once, in one thread.
    private static bool TryDraw(CellLimits limits, in PictureContent content, in CellFrameOptions options, out long rowSize)
    {
        var shared = new CellShared(limits);
        var all = options.Visible;
        shared.Begin(content, all, all, default);
        var renderer = new CellRenderer(limits, shared);
        var isBuilt = renderer.TryBuild(content, options, all);
        if (isBuilt)
        {
            renderer.DrawRows(new(new BitmapSpan(all.Size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight, new byte[all.Width * all.Height * 4], all.Width * 4), all, BlendSpace.Linear, null));
        }
        rowSize = shared.Rows.TakeListSize();
        return isBuilt;
    }
}
