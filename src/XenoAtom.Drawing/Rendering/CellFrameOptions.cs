// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>How a picture is drawn into cells. This is the same for all parts of it.</summary>
internal struct CellFrameOptions
{
    /// <summary>How long a side of a part can be, if it has to be short. A blurred layer that is larger is halved once more, or it is drawn in parts.</summary>
    public const int MaxLengthOfView = 2048;

    /// <summary>How many pixels all blurs of a picture can have at least, however small its target is. The renderer with a GPU counts all layers instead.</summary>
    public const long MinBlurredPixels = 1 << 26;

    // How many pixels the content of a blurred layer can have. As with the GPU, a small target does not make it coarse.
    private const long MinPixelsOfBlur = 1 << 20;
    private const long MaxPixelsOfBlur = 1 << 24;

    // How many blurs of the whole target a picture can have, or as many smaller ones as have the same pixels. A small picture can draw a blur four million
    // times, and each one takes as long as drawing thousands of shapes.
    private const int MaxBlursOfTarget = 256;

    /// <summary>Moves the picture to pixels.</summary>
    public Matrix3x2F64 Matrix;

    /// <summary>All pixels that are drawn, before, now or after this. The upper left corner is one of a cell.</summary>
    public Rect32 Visible;

    /// <summary>The full unclipped target rectangle for plane page planning (empty falls back to <see cref="Visible"/>).</summary>
    public RectF64 PlaneTarget;

    /// <summary>Whether a filter mirrors the finished pixels. The front of a plane then looks like its back before that.</summary>
    public bool IsMirrored;

    /// <summary>The pixels that a <see cref="Backdrop"/> can read. Beyond them, the ones at the edge are repeated.</summary>
    public Rect32 Cut;

    /// <summary>
    /// How far the pixels are from the ones of the target, or from the ones of a smaller copy of it. A blur begins at these, so that it does not matter where
    /// the layer around it has its place.
    /// </summary>
    public Size32 Way;

    /// <summary>Whether the cells get the numbers of sRGB, and not linear light.</summary>
    public bool IsEncoded;

    /// <summary>Whether the target only has numbers from 0 to 1.</summary>
    public bool IsClipped;

    /// <summary>How many bits the target has for a number, if gradients need a pattern against bands: 8, 10 or 0.</summary>
    public int DitheredBits;

    /// <summary>The effective display headroom for gain maps and HDR roll-off, or null when no headroom is active.</summary>
    public double? Headroom;

    /// <summary>How to draw glyphs.</summary>
    public TextOptions Text;

    /// <summary>The bounds, in pixels, of a layer around everything, whose shapes leave no seams, or null for none.</summary>
    public RectF64? SeamlessBounds;

    /// <summary>Whether everything is in <see cref="PictureRecorder.SharpEdges()"/>.</summary>
    public bool HasSharpEdges;

    /// <summary>How large the pictures of a blurred layer can be.</summary>
    public FilterLimits Blurs;

    /// <summary>How many commands, clips and layers in each other can still be drawn.</summary>
    public int MaxCommands;

    /// <inheritdoc cref="MaxCommands"/>
    public int MaxClips;

    /// <inheritdoc cref="MaxCommands"/>
    public int MaxLayers;

    /// <summary>How many pixels all blurs can still read together.</summary>
    public long MaxBlurredPixels;

    /// <summary>Whether nothing is drawn. Only the commands, the clips and the pixels of blurs count.</summary>
    public bool IsLeftOut;

    /// <summary>Creates the options for a target.</summary>
    /// <param name="matrix">Moves the picture to pixels.</param>
    /// <param name="visible">The pixels of the target.</param>
    /// <param name="isEncoded">Whether the cells get the numbers of sRGB, and not linear light.</param>
    /// <param name="isClipped">Whether the target only has numbers from 0 to 1.</param>
    /// <param name="ditheredBits">How many bits the target has for a number, if gradients need a pattern against bands: 8, 10 or 0.</param>
    /// <param name="text">How to draw glyphs.</param>
    /// <param name="headroom">The display headroom of the target, or null when unset.</param>
    public static CellFrameOptions Create(in Matrix3x2F64 matrix, Rect32 visible, bool isEncoded, bool isClipped, int ditheredBits, TextOptions text, double? headroom = null)
    {
        var maxPixels = Math.Max(2L * visible.Width * visible.Height, MinPixelsOfBlur);
        return new()
        {
            Matrix = matrix, Visible = visible, PlaneTarget = visible, Cut = visible, IsEncoded = isEncoded, IsClipped = isClipped, DitheredBits = ditheredBits, Headroom = headroom, Text = text,
            // A large target is drawn in parts, so a blur only has to fit into these. There is no limit for a length, because nothing is a texture.
            Blurs = maxPixels <= MaxPixelsOfBlur
                ? new(new(visible.Size, visible), maxPixels, int.MaxValue / 2)
                : new(new(new(Math.Min(visible.Width, MaxLengthOfView), Math.Min(visible.Height, MaxLengthOfView)), visible), MaxPixelsOfBlur, int.MaxValue / 2),
            MaxCommands = CellFrame.MaxCommands, MaxClips = CellFrame.MaxCommands, MaxLayers = CellFrame.MaxLayers,
            MaxBlurredPixels = Math.Max((long)MaxBlursOfTarget * visible.Width * visible.Height, MinBlurredPixels),
        };
    }
}
