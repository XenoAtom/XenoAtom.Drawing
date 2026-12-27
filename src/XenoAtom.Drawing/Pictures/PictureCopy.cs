// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Collections;

namespace XenoAtom.Drawing;

/// <summary>A copy of what is in a recorder. Its memory is used again, so a copy in each frame allocates nothing.</summary>
internal sealed class PictureCopy
{
    private readonly PictureLayers _layers = new() { Paths = new(), Runs = new() };
    private UnsafeList<PictureCommand> _commands = new();
    private UnsafeList<double> _numbers = new();
    private UnsafeList<Matrix3x2F64> _transforms = new();
    private UnsafeList<PictureClip> _clips = new();
    private UnsafeList<Stroke> _strokes = new();
    private UnsafeList<object> _objects = new();
    private PictureEffects _effects;
    private ClipReach _clipReach;
    private bool _hasImages;
    private bool _hasLiveImages;

    /// <summary>Gets what was copied last.</summary>
    public PictureContent Content => new()
    {
        Commands = _commands.AsSpan(),
        Numbers = _numbers.AsSpan(),
        Transforms = _transforms.AsSpan(),
        Clips = _clips.AsSpan(),
        Strokes = _strokes.AsSpan(),
        Objects = _objects.AsSpan(),
        Layers = _layers,
        Effects = _effects,
        ClipReach = _clipReach,
        HasImages = _hasImages,
        HasLiveImages = _hasLiveImages,
    };

    /// <summary>Replaces the copy.</summary>
    public void Set(in PictureContent content)
    {
        Clear();
        PictureLayers.Append(ref _commands, content.Commands);
        PictureLayers.Append(ref _numbers, content.Numbers);
        PictureLayers.Append(ref _transforms, content.Transforms);
        PictureLayers.Append(ref _clips, content.Clips);
        PictureLayers.Append(ref _strokes, content.Strokes);
        PictureLayers.Append(ref _objects, content.Objects);
        if (content.Layers is { } layers)
        {
            _layers.Append(layers);
        }
        (_effects, _clipReach, _hasImages, _hasLiveImages) = (content.Effects, content.ClipReach, content.HasImages, content.HasLiveImages);
    }

    /// <summary>Forgets the copy with all its objects. The memory stays.</summary>
    public void Clear()
    {
        _commands.Clear();
        _numbers.Clear();
        _transforms.Clear();
        _clips.Clear();
        _strokes.Clear();
        _objects.Clear();
        _layers.Paths!.RemoveFrom(0);
        _layers.RemoveFrom(0);
        _layers.Runs!.RemoveFrom(0);
        (_effects, _clipReach, _hasImages, _hasLiveImages) = (PictureEffects.None, default, false, false);
    }
}
