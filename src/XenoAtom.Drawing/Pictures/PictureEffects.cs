// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>What a picture does with the pixels below it, besides drawing over them. A layer in it that does this for its own content does not count.</summary>
[Flags]
internal enum PictureEffects : byte
{
    None = 0,

    /// <summary>It has a layer with another mode than <see cref="BlendMode.SourceOver"/>.</summary>
    Blends = 1,

    /// <summary>One of these modes also changes the pixels where the layer is empty, so the bounds do not say what changes.</summary>
    ReachesOut = 2,

    /// <summary>Its layer stays, also if its shapes give the same picture without it: a clip around it has to cut them once, and not each one.</summary>
    IsCutOnce = 4,
}

/// <summary>What the modes do.</summary>
internal static class BlendModeExtensions
{
    /// <summary>Gets whether a mode changes the pixels where the source is transparent.</summary>
    public static bool ReachesOut(this BlendMode mode)
        => mode is BlendMode.Clear or BlendMode.Source or BlendMode.SourceIn or BlendMode.SourceOut or BlendMode.DestinationIn or BlendMode.DestinationAtop;

    /// <summary>Gets what a layer with a mode does with the pixels below it.</summary>
    public static PictureEffects GetEffects(this BlendMode mode)
        => mode == BlendMode.SourceOver ? PictureEffects.None : mode.ReachesOut() ? PictureEffects.Blends | PictureEffects.ReachesOut : PictureEffects.Blends;
}
