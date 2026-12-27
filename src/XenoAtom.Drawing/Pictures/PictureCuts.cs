// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing;

/// <summary>
/// What is different in a picture that a <see cref="WorkLimiter"/> has cut. The picture that it comes from never changes and can be huge, so all other lists are
/// the ones of this picture. A command, a layer or a plane has the complement of its index for something in here.
/// </summary>
internal sealed class PictureCuts
{
    /// <summary>The commands of each content in which one was replaced, one content after the other. If only its last commands are missing, it is not here.</summary>
    public UnsafeList<PictureCommand> Commands = new();

    public UnsafeList<PictureLayer> Layers = new();

    public UnsafeList<PicturePlane> Planes = new();

    public UnsafeList<Picture> Pictures = new();

    /// <summary>Forgets everything. The memory stays.</summary>
    public void Clear()
    {
        Commands.Clear();
        Layers.Clear();
        Planes.Clear();
        Pictures.Clear();
    }
}

internal sealed partial class PictureLayers
{
    /// <summary>What replaces something in these lists, or null for a picture that is not cut.</summary>
    public PictureCuts? Cuts { get; private set; }

    /// <summary>Takes the lists of another picture, to replace something in them.</summary>
    /// <param name="source">The layers of the picture, or null if it has none.</param>
    public void BeginCut(PictureLayers? source)
    {
        Cuts ??= new();
        if (source is not null)
        {
            // The lists are values that share their arrays. Nobody changes them as long as a frame has them.
            (Layers, Commands, Clips, Planes, Paths, Runs) = (source.Layers, source.Commands, source.Clips, source.Planes, source.Paths, source.Runs);
        }
    }

    /// <summary>Forgets the lists of the other picture.</summary>
    public void EndCut()
    {
        (Layers, Commands, Clips, Planes, Paths, Runs) = (new(), new(), new(), null, null, null);
        Cuts!.Clear();
    }
}

/// <summary>What a cut picture shows of another one.</summary>
internal sealed class PictureCut
{
    private Picture? _source;
    private PictureLayers? _layers;
    private int _firstCommand;
    private int _commandCount;
    private int _clipCount;

    /// <summary>Changes what it shows.</summary>
    /// <param name="source">The picture, or null for none.</param>
    /// <param name="layers">Its layers with something that is replaced, or null if nothing is.</param>
    /// <param name="firstCommand">0 for the commands of the picture, or the complement of the index of the first one in <see cref="PictureCuts.Commands"/>.</param>
    /// <param name="commandCount">How many commands are left.</param>
    /// <param name="clipCount">How many clips are left.</param>
    public void Set(Picture? source, PictureLayers? layers, int firstCommand, int commandCount, int clipCount)
        => (_source, _layers, _firstCommand, _commandCount, _clipCount) = (source, layers, firstCommand, commandCount, clipCount);

    /// <summary>Gets what is left of the picture.</summary>
    /// <param name="owner">The cut picture.</param>
    [MethodImpl(MethodImplOptions.NoInlining)] // Otherwise the contents in here are cleared for each picture that is not cut
    public PictureContent GetContent(Picture owner)
    {
        var content = _source!.Content;
        return Apply(content, owner, _layers, _firstCommand, _commandCount, _clipCount) with { Effects = owner.Effects };
    }

    /// <summary>Gets what is left of a content.</summary>
    /// <param name="content">All of it.</param>
    /// <param name="owner">The cut picture, or null for what a renderer draws itself.</param>
    /// <param name="layers">As in <see cref="Set"/>.</param>
    /// <param name="firstCommand">As in <see cref="Set"/>.</param>
    /// <param name="commandCount">As in <see cref="Set"/>.</param>
    /// <param name="clipCount">As in <see cref="Set"/>.</param>
    public static PictureContent Apply(scoped in PictureContent content, Picture? owner, PictureLayers? layers, int firstCommand, int commandCount, int clipCount) => content with
    {
        Owner = owner,
        Commands = firstCommand >= 0 ? content.Commands[..commandCount] : layers!.Cuts!.Commands.AsSpan().Slice(~firstCommand, commandCount),
        Clips = content.Clips[..clipCount],
        Layers = layers ?? content.Layers,
    };
}

public sealed partial class Picture
{
    // The PictureCut of a picture that is cut for one frame, whose own lists are empty. In all others, the PictureWork, after a renderer has asked for it. Two
    // threads may both find it, but they find the same.
    private volatile object? _cutOrWork;

    private Picture(PictureCut cut) : this() => _cutOrWork = cut;

    /// <summary>Gets what the picture costs, or null as long as nobody has asked: see <see cref="PictureWork.Get"/>.</summary>
    internal PictureWork? Work
    {
        get => _cutOrWork as PictureWork;
        set => _cutOrWork = value;
    }

    /// <summary>Creates a picture that shows a part of others, one after the other.</summary>
    internal static Picture CreateCut() => new(new PictureCut());

    /// <summary>Changes what a cut picture shows. It keeps the bounds and the effects of its source, so what is drawn around it does not change.</summary>
    /// <param name="source">As in <see cref="PictureCut.Set"/>.</param>
    /// <param name="layers">As in <see cref="PictureCut.Set"/>.</param>
    /// <param name="firstCommand">As in <see cref="PictureCut.Set"/>.</param>
    /// <param name="commandCount">As in <see cref="PictureCut.Set"/>.</param>
    /// <param name="clipCount">As in <see cref="PictureCut.Set"/>.</param>
    /// <param name="effects">What it has besides the effects of the source.</param>
    internal void SetCut(Picture source, PictureLayers? layers, int firstCommand, int commandCount, int clipCount, PictureEffects effects)
    {
        ((PictureCut)_cutOrWork!).Set(source, layers, firstCommand, commandCount, clipCount);
        (Bounds, OuterBounds, ClipReach) = (source.Bounds, source.OuterBounds, source.ClipReach);
        (Depth, Effects, HasImages, HasLiveImages) = (source.Depth, source.Effects | effects, source.HasImages, source.HasLiveImages);
    }

    /// <summary>Forgets the source, so that nothing keeps it alive.</summary>
    internal void EndCut() => ((PictureCut)_cutOrWork!).Set(null, null, 0, 0, 0);
}
