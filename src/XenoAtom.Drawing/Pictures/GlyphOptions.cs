// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>How the glyphs of one text are drawn. The default is what the <see cref="RenderOptions"/> of the frame say.</summary>
/// <remarks>
/// Each option takes something away from the frame. None can add colored edges, because only a frame knows the pixels of its screen.
/// </remarks>
/// <example>
/// <code>
/// var options = new GlyphOptions { IsGray = true };
/// foreach (TextRun run in layout.Runs)
/// {
///     if (run.Glyphs is { } glyphs)
///     {
///         recorder.DrawGlyphs(glyphs, Colors.Black, options, Matrix3x2F64.CreateTranslation(20, 40));
///     }
/// }
/// </code>
/// </example>
public readonly record struct GlyphOptions
{
    /// <summary>
    /// Gets whether the edges are gray, also in a frame with a <see cref="RenderOptions.SubpixelOrder"/>. This is for a text over something that is not
    /// opaque, or that moves.
    /// </summary>
    /// <remarks>
    /// <c>-webkit-font-smoothing: antialiased</c> of a web page is this, and nothing else. On macOS it also turns off that letters are drawn thicker, which this
    /// library never does.
    /// </remarks>
    public bool IsGray { get; init; }

    /// <summary>
    /// Gets whether each glyph is at its exact place and has its exact outline. This is for a text that moves or zooms slowly, which would jump from pixel to
    /// pixel otherwise.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Without this, a small letter that is not turned stands on a whole pixel and at one of four places along its line, and its height can be fitted to pixels
    /// (see <see cref="RenderOptions.IsSmallTextFitted"/>). So a text that stands still is sharper without it.
    /// </para>
    /// <para>The place is exact to 1/32 of a pixel. A letter that moves needs up to 256 images instead of 4, and a renderer makes each one when it is first seen.</para>
    /// </remarks>
    public bool IsExact { get; init; }
}
