// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.InteropServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing;

/// <summary>A part of a picture that is drawn as a whole.</summary>
/// <param name="bounds">
/// What is in it, with room for small text, as <see cref="Picture.OuterBounds"/>. It is in the space of the picture. If nothing can be seen, it is empty.
/// </param>
/// <param name="firstCommand">Its first command, in <see cref="PictureLayers.Commands"/>.</param>
/// <param name="commandCount">The number of its commands.</param>
/// <param name="firstClip">Its first clip, in <see cref="PictureLayers.Clips"/>.</param>
/// <param name="clipCount">The number of its clips.</param>
/// <param name="clipReach">How far outside of the bounds its pixels can be.</param>
/// <param name="style">How it is drawn.</param>
internal readonly struct PictureLayer(RectF64 bounds, int firstCommand, int commandCount, int firstClip, int clipCount, ClipReach clipReach, PictureLayerStyle style)
{
    public readonly RectF64 Bounds = bounds;
    public readonly int FirstCommand = firstCommand;
    public readonly int CommandCount = commandCount;
    public readonly int FirstClip = firstClip;
    public readonly int ClipCount = clipCount;
    public readonly ClipReach ClipReach = clipReach;
    public readonly PictureLayerStyle Style = style;

    /// <summary>Returns whether another layer has the same values and the same indices.</summary>
    public bool IsSame(in PictureLayer other)
        => Bounds == other.Bounds && FirstCommand == other.FirstCommand && CommandCount == other.CommandCount && FirstClip == other.FirstClip && ClipCount == other.ClipCount
            && ClipReach == other.ClipReach && Style == other.Style;

    /// <summary>Gets a rectangle around all pixels that show something of its content, before its filter.</summary>
    /// <param name="matrix">Moves the layer to pixels.</param>
    public RectF64 GetContentInPixels(in Matrix3x2F64 matrix) => Style.Effects.GetPixels(ClipReach.GetPixels(Bounds, matrix));
}

/// <summary>How a layer is drawn, besides its opacity, which is in its command.</summary>
/// <param name="IsSeamless">Whether it has <see cref="LayerOptions.IsSeamless"/>.</param>
/// <param name="BlendMode">A mode that exists, but never <see cref="BlendMode.Destination"/>.</param>
/// <param name="Effects">What is in its content. What this does with the pixels below it, the layer keeps to itself.</param>
/// <param name="Filter">What changes the finished layer before all that.</param>
internal readonly record struct PictureLayerStyle(bool IsSeamless, BlendMode BlendMode, PictureEffects Effects, PictureLayerFilter Filter)
{
    // The space and 1, or 0 for none. So it needs no room of its own beside the other small values.
    private readonly byte _blendSpace;

    // What an open layer does with the pixels below it because of its backdrops.
    private const PictureEffects EffectsOfBackdrops = PictureEffects.Blends | PictureEffects.HasBackdrop | PictureEffects.HasLimitedBackdrop;

    /// <summary>Gets whether a backdrop in it also sees what is below the layer.</summary>
    public bool IsOpen => (Effects & PictureEffects.IsOpen) != 0;

    /// <summary>What its content and its filter mix, or null for what is mixed around it. It is a space that exists.</summary>
    public BlendSpace? BlendSpace
    {
        get => _blendSpace == 0 ? null : (BlendSpace)(_blendSpace - 1);
        init => _blendSpace = value is { } space ? (byte)(space.Normalize() + 1) : (byte)0;
    }

    /// <summary>
    /// Whether it is no group, but the scope of <see cref="PictureRecorder.SharpEdges()"/>. Then it has nothing else, and what is in it does the same with the
    /// pixels below as in a <see cref="Picture"/>.
    /// </summary>
    public bool HasSharpEdges { get; init; }

    /// <summary>Gets whether its shapes give the same picture without the layer, if this one is opaque.</summary>
    public bool ChangesNothing => this with { Effects = Effects & ~(PictureEffects.AlsoInLayers | (IsOpen ? PictureEffects.IsOpen | EffectsOfBackdrops : PictureEffects.None)) } == default;

    /// <summary>Gets the same where some space is mixed around the layer. One with this space needs none of its own.</summary>
    public bool ChangesNothingIn(BlendSpace around) => _blendSpace == 0 ? ChangesNothing : HasSpaceOf(around) && (this with { BlendSpace = null }).ChangesNothing;

    /// <summary>Gets whether its content is mixed as what is around it.</summary>
    /// <param name="around">What is mixed there.</param>
    public bool HasSpaceOf(BlendSpace around) => _blendSpace == 0 || BlendSpace == around;

    /// <summary>Gets what is in a picture because of the layer.</summary>
    public PictureEffects OuterEffects
        => HasSharpEdges ? Effects : BlendMode.GetEffects() | (Effects & PictureEffects.AlsoInLayers) | (Filter.Deviation > 0 ? PictureEffects.HasSlowChanges : PictureEffects.None) | (IsOpen ? Effects & EffectsOfBackdrops : PictureEffects.None);

    /// <summary>Gets whether it also changes pixels in which nothing of it is.</summary>
    public bool ReachesOut => HasSharpEdges ? (Effects & PictureEffects.ReachesOut) != 0 : BlendMode.ReachesOut();
}

/// <summary>What changes the pixels of a finished layer, in this order. The default value changes nothing.</summary>
/// <param name="Deviation">The standard deviation of a blur in the space of the picture, or 0 for none.</param>
/// <param name="Matrix">
/// The index of the numbers of a <see cref="ColorMatrix"/> in the picture and 1, or 0 for none. If it is negative, there is neither a matrix nor a blur nor a
/// color, but a graph: this is the complement of the index of its first number.
/// </param>
/// <param name="Color">The color of all pixels, or null for their own ones.</param>
internal readonly record struct PictureLayerFilter(double Deviation, int Matrix, Color? Color)
{
    private readonly byte _blurQuality;

    /// <summary>Whether it has <see cref="LayerOptions.IsLuminanceMask"/>, which changes the pixels after the matrix and before the color.</summary>
    public bool IsLuminanceMask { get; init; }

    /// <summary>How the blur balances speed against exactness, or null to inherit from <see cref="RenderOptions.BlurQuality"/>.</summary>
    public BlurQuality? BlurQuality
    {
        get => _blurQuality == 0 ? null : (BlurQuality)(_blurQuality - 1);
        init => _blurQuality = value is { } quality ? (byte)(quality.Normalize() + 1) : (byte)0;
    }

    /// <summary>
    /// How many numbers a graph has in the picture before the ones of its steps: the index of the <see cref="FilterGraph"/> among the objects, and where the
    /// finished layer can be seen.
    /// </summary>
    public const int LengthBeforeGraph = 5;

    /// <summary>Gets whether it is a graph: a <see cref="LayerOptions.Filter"/>.</summary>
    public bool HasGraph => Matrix < 0;

    /// <summary>Gets the index of the first number of the graph, if there is one.</summary>
    public int FirstNumberOfGraph => ~Matrix;

    /// <summary>How far a pixel can be seen after a blur, in standard deviations. Of what is farther away, less than 0.05 % is left out.</summary>
    public const double ReachOfBlur = 3.5;

    /// <summary>Gets where something can be seen after the blur. For a graph, only the picture knows this.</summary>
    public RectF64 GetBounds(RectF64 bounds) => Deviation > 0 && !bounds.IsEmpty ? bounds.Inflate(Deviation * ReachOfBlur) : bounds;

    /// <summary>
    /// Gets how many pixels beside a pixel a renderer can read for its blur: to the left and to the right, and up and down. Without a blur, there are none. For
    /// a graph, only the picture knows this.
    /// </summary>
    /// <remarks>
    /// A part of a frame needs what is below a <see cref="Backdrop"/> so far around it. A change of a pixel can be seen as far away, but never beyond
    /// the bounds of the layer or of the backdrop.
    /// </remarks>
    /// <param name="matrix">Moves the picture to pixels.</param>
    /// <param name="blurQuality">The blur quality of the frame, or <see langword="null"/> for the upper bound across all qualities.</param>
    public Size32 GetReach(in Matrix3x2F64 matrix, BlurQuality? blurQuality = Drawing.BlurQuality.Exact)
    {
        if (!(Deviation > 0))
        {
            return default;
        }
        var ellipse = BlurEllipse.Create(Deviation, matrix);
        if ((BlurQuality ?? blurQuality) is { } quality)
        {
            return BlurFormula.GetReach(ellipse, quality == Drawing.BlurQuality.Fast);
        }
        var exact = BlurFormula.GetReach(ellipse, isFast: false);
        var fast = BlurFormula.GetReach(ellipse, isFast: true);
        return new(Math.Max(exact.Width, fast.Width), Math.Max(exact.Height, fast.Height));
    }
}

/// <summary>
/// The layers of a picture. The commands and the clips of each one are together, and count from its first clip. So a layer is like a picture of
/// its own, but its shapes, matrices and strokes are the ones of the picture.
/// </summary>
internal sealed partial class PictureLayers
{
    public UnsafeList<PictureLayer> Layers = new();
    public UnsafeList<PictureCommand> Commands = new();
    public UnsafeList<PictureClip> Clips = new();

    /// <summary>The planes recorded in this picture, allocated lazily on the first plane so 2D pictures pay nothing.</summary>
    public PicturePlanes? Planes { get; private set; }

    /// <summary>Gets the number of recorded planes.</summary>
    public int PlanesCount => Planes?.Count ?? 0;

    /// <summary>Gets the number of recorded spaces.</summary>
    public int SpacesCount => Planes?.SpacesCount ?? 0;

    /// <summary>Gets the number of recorded space child descriptors.</summary>
    public int SpaceChildrenCount => Planes?.SpaceChildren.Count ?? 0;

    /// <summary>
    /// The paths that a recorder has copied, or null in a finished picture, where they are objects. They are here and not in the content, because each picture
    /// in another one pays for what is there.
    /// </summary>
    public PicturePaths? Paths { get; set; }

    /// <summary>The same for the glyphs that a recorder has copied.</summary>
    public PictureRuns? Runs { get; set; }

    /// <summary>Adds a layer.</summary>
    /// <returns>Its index.</returns>
    public int Add(RectF64 bounds, ReadOnlySpan<PictureCommand> commands, ReadOnlySpan<PictureClip> clips, ClipReach clipReach, PictureLayerStyle style)
    {
        Layers.Add(new(bounds, Commands.Count, commands.Length, Clips.Count, clips.Length, clipReach, style));
        Append(ref Commands, commands);
        Append(ref Clips, clips);
        return Layers.Count - 1;
    }

    /// <summary>Appends extra clips belonging to the most recently added layer (such as compacted per-run clips of a space).</summary>
    public void AppendClips(ReadOnlySpan<PictureClip> clips) => Append(ref Clips, clips);

    /// <summary>Adds a plane referencing an inner layer.</summary>
    /// <returns>Its index in <see cref="Planes"/>.</returns>
    public int AddPlane(int layerIndex, in Matrix4x4F64 transform, in PlaneOptions options)
    {
        Planes ??= new();
        return Planes.Add(layerIndex, transform, options);
    }

    /// <summary>Adds a space referencing its inner layer and child plane descriptors.</summary>
    /// <returns>Its index in <see cref="PicturePlanes.Spaces"/>.</returns>
    public int AddSpace(int layerIndex, ReadOnlySpan<PictureSpaceChild> children)
    {
        Planes ??= new();
        return Planes.AddSpace(layerIndex, children);
    }

    /// <summary>Removes the last layers, planes, and spaces.</summary>
    /// <param name="count">How many layers stay.</param>
    /// <param name="planesCount">How many planes stay.</param>
    /// <param name="spacesCount">How many spaces stay.</param>
    public void RemoveFrom(int count, int planesCount = 0, int spacesCount = 0)
    {
        if (count < Layers.Count)
        {
            Commands.UnsafeSetCount(Layers[count].FirstCommand);
            Clips.UnsafeSetCount(Layers[count].FirstClip);
            Layers.UnsafeSetCount(count);
        }
        Planes?.RemoveFrom(planesCount, spacesCount);
    }

    /// <summary>
    /// Adds the layers, planes, spaces, copied paths and copied glyphs of another picture. The caller moves the indices in the copied layers, clips and commands.
    /// </summary>
    public void Append(PictureLayers other)
    {
        var layers = Layers.Count;
        Append(ref Layers, other.Layers.AsSpan());
        Append(ref Commands, other.Commands.AsSpan());
        Append(ref Clips, other.Clips.AsSpan());
        if (other.Planes is { } planes && (planes.Count > 0 || planes.SpacesCount > 0))
        {
            Planes ??= new();
            Planes.Append(planes, layers);
        }
        if (other.Paths is { } paths)
        {
            Paths!.Append(paths);
        }
        if (other.Runs is { } runs)
        {
            Runs!.Append(runs);
        }
    }

    /// <summary>Creates the ones of a finished picture, which never change.</summary>
    public PictureLayers Copy() => new()
    {
        Layers = new(Layers.ToArray()),
        Commands = new(Commands.ToArray()),
        Clips = new(Clips.ToArray()),
        Planes = Planes is { } planes && (planes.Count > 0 || planes.SpacesCount > 0) ? planes.Copy() : null,
    };

    /// <summary>Returns whether another recorder has the same layers, planes, copied paths and copied glyphs, at the same places in its lists.</summary>
    public bool HasSameContent(PictureLayers other)
    {
        if (Layers.Count != other.Layers.Count || PlanesCount != other.PlanesCount || SpacesCount != other.SpacesCount)
        {
            return false;
        }
        for (var i = 0; i < Layers.Count; i++)
        {
            if (!Layers.UnsafeGetRefAt(i).IsSame(other.Layers.UnsafeGetRefAt(i)))
            {
                return false;
            }
        }
        return HasSameBits(Commands.AsSpan(), other.Commands.AsSpan()) && PictureClip.AreSame(Clips.AsSpan(), other.Clips.AsSpan())
            && Paths!.HasSameContent(other.Paths!) && Runs!.HasSameContent(other.Runs!)
            && (PlanesCount + SpacesCount == 0 || Planes!.HasSameContent(other.Planes!));
    }

    /// <summary>Returns whether two lists have the same values, bit by bit. Only for a type without gaps between its fields: what is in a gap can be anything.</summary>
    public static bool HasSameBits<T>(ReadOnlySpan<T> first, ReadOnlySpan<T> second) where T : unmanaged
        => MemoryMarshal.AsBytes(first).SequenceEqual(MemoryMarshal.AsBytes(second));

    /// <summary>Adds values to a list.</summary>
    public static void Append<T>(ref UnsafeList<T> list, ReadOnlySpan<T> values)
    {
        var count = list.Count;
        list.UnsafeSetCount(count + values.Length);
        values.CopyTo(list.AsSpan()[count..]);
    }
}
