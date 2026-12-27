// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing.Vulkan;

// The limits that a frame has reached. A frame below them does not pay for this: all of it is in branches that it never takes, or at the end.
internal sealed partial class FrameBuilder
{
    // Each build begins with none. So nobody hears of a failure if the frame was built again without it.
    private RenderLimitKinds _omittedBy;
    private RenderLimitKinds _reducedBy;

    /// <summary>Gets what the frame lacks, when it is drawn.</summary>
    public RenderResult GetResult() => new()
    {
        OmittedBy = _omittedBy | Layers.OmittedBy,
        ReducedBy = _reducedBy | (_cache.HasTooManyDashes() ? RenderLimitKinds.Paths : RenderLimitKinds.None)
            | (_images.HasFailedLevels || _images.FailedWindows > 0 ? RenderLimitKinds.Memory : RenderLimitKinds.None),
    };

    private void AddLimit(RenderLimitKinds kind) => _omittedBy |= kind;

    // How many pictures with a limit the frame has until now
    private int _pictureCount;

    // A picture with a limit of its own, or one that is cut. The first one leaves a part of everything for what comes after it, such as the toolbar of a browser: see
    // PictureReserve. No other picture pays for the question.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddRarePicture(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip, bool skipsFirst)
    {
        var picture = content.GetPicture(command);
        if (command.MaxWork == 0)
        {
            Add(picture.Content, transform, clip, skipsFirst);
            return;
        }
        var (commands, clips, looks) = (PictureReserve.Take(ref _commandsLeft), PictureReserve.Take(ref _clipsLeft), PictureReserve.Take(ref _looksLeft));
        var (maxInstances, maxClips, maxShapes, number) = (_maxInstances, _maxClips, _maxShapes, _cache.Picture);
        var (layers, paints) = (Layers.BeginPicture(), Paints.BeginPicture());
        _maxInstances = PictureReserve.GetMax(maxInstances, Math.Max(Instances.Count, Solids.Count));
        (_maxClips, _maxShapes) = (PictureReserve.GetMax(maxClips, _clips.Count), PictureReserve.GetMax(maxShapes, Shapes.Count));
        _cache.Picture = number == 0 ? ++_pictureCount : number;
        try
        {
            Add(picture.Content, transform, clip, skipsFirst);
        }
        finally
        {
            (_maxInstances, _maxClips, _maxShapes, _cache.Picture) = (maxInstances, maxClips, maxShapes, number);
        }
        (_commandsLeft, _clipsLeft, _looksLeft) = (Math.Max(_commandsLeft, 0) + commands, _clipsLeft + clips, Math.Max(_looksLeft, 0) + looks);
        Layers.EndPicture(layers);
        Paints.EndPicture(paints);
    }

    // For a shape without instances. If its edges had no place, whoever made its tiles has said so.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddLimitOf(in CachedTiles tiles)
    {
        if (tiles.HasTooManyLines)
        {
            AddLimit(RenderLimitKinds.Paths);
        }
        else if (tiles.SolidCount + tiles.TileCount > 0)
        {
            AddLimit(RenderLimitKinds.Shapes);
        }
    }
}
