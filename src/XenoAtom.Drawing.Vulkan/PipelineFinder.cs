// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Vulkan;

/// <summary>Finds what the layers, the filters and the images of a picture need from the GPU, also in the pictures that it draws.</summary>
/// <remarks>What nobody can see counts too, because it is not known yet where the picture will be drawn. A color font does not say here what is in its glyphs.</remarks>
/// <param name="slots">What the slots show now.</param>
internal sealed class PipelineFinder(FrameSlots slots)
{
    // A picture can draw another one very often, so each is read once for each way to mix colors. They wait in a list, and not on the stack.
    private readonly HashSet<(Picture Picture, bool IsEncoded)> _found = [];
    private readonly Stack<(Picture Picture, bool IsEncoded)> _next = new();
    private bool _isFrameEncoded;

    /// <summary>Gets for linear light, and then for the numbers of sRGB, whether something is drawn into a texture like the page of a layer.</summary>
    public bool[] HasPages { get; } = new bool[2];

    /// <summary>Gets the same for the shapes of seamless layers.</summary>
    public bool[] HasSeamlessLayers { get; } = new bool[2];

    /// <summary>Gets the modes other than <see cref="BlendMode.SourceOver"/>.</summary>
    public HashSet<BlendMode> Modes { get; } = [];

    /// <summary>Gets the ways from <see cref="BlendWay.Filter"/> on that the steps of filters need.</summary>
    public HashSet<BlendWay> FilterWays { get; } = [];

    /// <summary>Gets whether a picture image is converted at the end: from the numbers of sRGB, or from the target that a mode or a backdrop in it needs.</summary>
    public bool HasConvertedImage { get; private set; }

    /// <summary>Gets whether there is a video.</summary>
    public bool HasVideos { get; private set; }

    /// <summary>Reads a picture that is drawn into the target of a frame.</summary>
    public void Find(Picture picture, bool isEncoded)
    {
        _isFrameEncoded = isEncoded;
        HasPages[isEncoded ? 1 : 0] = HasModes(picture);
        Add(picture, isEncoded);
        while (_next.TryPop(out var next))
        {
            var content = next.Picture.Content;
            Read(content, content.Commands, next.IsEncoded);
            Read(content, content.Layers is { } layers ? layers.Commands.AsSpan() : default, next.IsEncoded); // The ones in all of its layers
        }
    }

    private static bool HasModes(Picture picture) => (picture.Content.Effects & PictureEffects.Blends) != 0;

    private void Add(Picture picture, bool isEncoded)
    {
        if (_found.Add((picture, isEncoded)))
        {
            _next.Push((picture, isEncoded));
        }
    }

    private void Read(in PictureContent content, ReadOnlySpan<PictureCommand> commands, bool isEncoded)
    {
        var space = isEncoded ? 1 : 0;
        foreach (ref readonly var command in commands)
        {
            switch (command.Kind)
            {
                case PictureCommandKind.Picture:
                    Add((Picture)content.Objects[command.Shape], isEncoded);
                    break;
                case PictureCommandKind.Layer when !content.IsOnlyMoved(command):
                    ref readonly var style = ref content.GetLayer(command).Style;
                    HasPages[space] = true;
                    HasSeamlessLayers[space] |= style.IsSeamless;
                    if (style.BlendMode != BlendMode.SourceOver)
                    {
                        Modes.Add(style.BlendMode);
                    }
                    AddFilter(content, style.Filter, isEncoded);
                    break;
                case PictureCommandKind.Backdrop:
                    Modes.Add(BlendMode.Source); // It replaces what is below it
                    goto case PictureCommandKind.BackdropOfLayer;
                case PictureCommandKind.BackdropOfLayer:
                    FilterWays.Add(BlendWay.Filter); // It reads a copy, and never the pixels that it changes
                    AddFilter(content, content.GetBackdrop(command.Shape), isEncoded);
                    break;
                default:
                    if (LiveImageFinder.GetImage(content, command) is { } image)
                    {
                        AddImage(slots.GetDrawn(image, needsAllPixels: false));
                    }
                    break;
            }
        }
    }

    private void AddImage(ImageSource? source)
    {
        HasVideos |= source is VideoFrame;
        if (source is PictureImage image)
        {
            // Without a space of its own, it has the one of the frame, also in another image.
            var isEncoded = image.BlendSpace is { } own ? own == BlendSpace.EncodedSrgb : _isFrameEncoded;
            HasPages[isEncoded ? 1 : 0] = true;
            HasConvertedImage |= isEncoded || HasModes(image.Picture);
            Add(image.Picture, isEncoded);
        }
    }

    private void AddFilter(in PictureContent content, in PictureLayerFilter filter, bool isEncoded)
    {
        if (filter.Deviation > 0)
        {
            FilterWays.Add(BlendWay.Filter);
        }
        if (!filter.HasGraph)
        {
            return;
        }
        var graph = content.GetFilterGraph(filter, out _);
        foreach (ref readonly var node in graph.Nodes[1..]) // Without the source
        {
            FilterWays.Add(BlendWay.FilterProgram);
            if (node.Kind is FilterNodeKind.Blur or FilterNodeKind.DropShadow)
            {
                FilterWays.Add(BlendWay.Filter);
            }
            else if (node.Kind is FilterNodeKind.Morphology or FilterNodeKind.Convolution or FilterNodeKind.Displacement or FilterNodeKind.Noise or FilterNodeKind.Light)
            {
                FilterWays.Add(BlendWay.FilterNeighbors);
            }
        }
        foreach (var picture in graph.Pictures)
        {
            Add(picture, isEncoded);
        }
    }
}
