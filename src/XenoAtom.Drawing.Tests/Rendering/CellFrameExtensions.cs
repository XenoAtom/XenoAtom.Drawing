namespace XenoAtom.Drawing.Tests.Rendering;

/// <summary>Builds a <see cref="CellFrame"/> alone, without a renderer.</summary>
internal static class CellFrameExtensions
{
    /// <summary>Builds a part of a frame, as <see cref="CellFrame.TryBuild"/> says. Its blurred backdrops have no picture.</summary>
    public static bool TryBuildCells(this CellFrame frame, in PictureContent content, in Matrix3x2F64 transform, Rect32 view, Rect32 visible, bool isEncoded, bool isClipped, int ditheredBits, TextOptions text, bool isLimited)
        => frame.TryBuild(content, CellFrameOptions.Create(transform, visible, isEncoded, isClipped, ditheredBits, text), view, isLimited);
}
