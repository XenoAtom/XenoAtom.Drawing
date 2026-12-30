// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Vulkan;

/// <summary>Finds what the layers, the filters, the planes and the images of a picture need from the GPU, also in the pictures that it draws.</summary>
/// <remarks>What nobody can see counts too, because it is not known yet where the picture will be drawn. A color font does not say here what is in its glyphs.</remarks>
/// <param name="slots">What the slots show now.</param>
internal sealed class PipelineFinder(FrameSlots slots)
{
    // A picture can draw another one very often, so each is read once for each way to mix colors, and so is each of its layers. They wait in a list, and not on the
    // stack. The commands of the picture itself have the layer -1.
    private readonly HashSet<(Picture Picture, int Layer, ColorMixing Mixing)> _found = [];
    private readonly Stack<(Picture Picture, int Layer, ColorMixing Mixing)> _next = new();
    private BlendSpace _frameSpace;

    /// <summary>Gets the ways to mix colors in textures like the pages of layers.</summary>
    public HashSet<ColorMixing> Pages { get; } = [];

    /// <summary>Gets the same for the shapes of seamless layers.</summary>
    public HashSet<ColorMixing> SeamlessLayers { get; } = [];

    /// <summary>Gets the modes other than <see cref="BlendMode.SourceOver"/>, with whether they run in Display P3.</summary>
    public HashSet<(BlendMode Mode, bool IsDisplayP3)> Modes { get; } = [];

    /// <summary>Gets the ways from <see cref="BlendWay.Filter"/> on that the steps of filters need.</summary>
    public HashSet<BlendWay> FilterWays { get; } = [];

    /// <summary>
    /// Gets whether a picture image or the page of a plane is converted at the end: from the numbers of sRGB, or from the target that a mode or a backdrop in it needs.
    /// </summary>
    public bool HasConvertedPage { get; private set; }

    /// <summary>Gets whether there is a plane with a page of its own, drawn into a linear or sRGB target.</summary>
    public bool HasPlanes { get; private set; }

    /// <summary>Gets whether there is a plane with a page of its own, drawn into a Display P3 target.</summary>
    public bool HasDisplayP3Planes { get; private set; }

    /// <summary>Gets whether there is a 3D space that can draw split plane components into a linear or sRGB target.</summary>
    public bool HasSpaces { get; private set; }

    /// <summary>Gets whether there is a 3D space that can draw split plane components into a Display P3 target.</summary>
    public bool HasDisplayP3Spaces { get; private set; }

    /// <summary>Gets whether there is a video.</summary>
    public bool HasVideos { get; private set; }

    /// <summary>Gets whether there is an HDR video that can use highlight roll-off.</summary>
    public bool HasHdrVideos { get; private set; }

    /// <summary>Gets whether there is a <see cref="GainMapImage"/>.</summary>
    public bool HasGainMaps { get; private set; }

    /// <summary>Gets whether there is an HDR <see cref="Bitmap"/> with <see cref="Bitmap.PeakLuminance"/>.</summary>
    public bool HasRollOffBitmaps { get; private set; }

    /// <summary>Reads a picture that is drawn into the target of a frame.</summary>
    /// <param name="picture">The picture.</param>
    /// <param name="mixing">How the frame mixes colors.</param>
    public void Find(Picture picture, ColorMixing mixing)
    {
        _frameSpace = mixing.BlendSpace;
        if ((picture.Effects & PictureEffects.Blends) != 0)
        {
            Pages.Add(mixing);
        }
        Add(picture, mixing);
        while (_next.TryPop(out var next))
        {
            var content = next.Picture.Content;
            Read(next.Picture, next.Layer < 0 ? content : content.GetContent(content.GetLayer(next.Layer)), next.Mixing);
        }
    }

    private void Add(Picture picture, ColorMixing mixing, int layer = -1)
    {
        if (_found.Add((picture, layer, mixing)))
        {
            _next.Push((picture, layer, mixing));
        }
    }

    // The content is the one of the picture, or of a layer in it.
    private void Read(Picture picture, in PictureContent content, ColorMixing mixing)
    {
        foreach (ref readonly var command in content.Commands)
        {
            switch (command.Kind)
            {
                case PictureCommandKind.Picture:
                    Add(content.GetPicture(command), mixing);
                    break;
                case PictureCommandKind.Layer:
                    if (!content.IsOnlyMoved(command, mixing.BlendSpace))
                    {
                        AddLayer(content, content.GetLayer(command), mixing);
                    }
                    else if (content.TryGetBackdropOfLayer(content.GetLayer(command), out _))
                    {
                        Modes.Add((BlendMode.Source, mixing.BlendSpace.IsDisplayP3())); // It is drawn as a backdrop without a layer
                    }
                    Add(picture, mixing.GetInLayer(content.GetLayer(command).Style), command.Shape);
                    break;
                case PictureCommandKind.Plane:
                    AddPlane(picture, content, content.GetPlane(command), mixing);
                    break;
                case PictureCommandKind.Space:
                    AddSpace(picture, content, content.GetSpace(command), mixing);
                    break;
                case PictureCommandKind.Backdrop:
                    Modes.Add((BlendMode.Source, mixing.BlendSpace.IsDisplayP3())); // It replaces what is below it
                    goto case PictureCommandKind.BackdropOfLayer;
                case PictureCommandKind.BackdropOfLayer:
                    FilterWays.Add(BlendWay.Filter); // It reads a copy, and never the pixels that it changes
                    AddFilter(content, content.GetBackdrop(command.Shape), mixing);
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

    private void AddLayer(in PictureContent content, in PictureLayer layer, ColorMixing mixing)
    {
        var (style, inner) = (layer.Style, mixing.GetInLayer(layer.Style));
        Pages.Add(inner);
        if (style.IsSeamless)
        {
            SeamlessLayers.Add(inner);
        }
        if (style.BlendMode != BlendMode.SourceOver)
        {
            Modes.Add((style.BlendMode, mixing.BlendSpace.IsDisplayP3()));
        }
        AddFilter(content, style.Filter, inner);
        if (inner != mixing && content.TryGetBackdropOfLayer(layer, out var backdrop))
        {
            AddFilter(content, content.GetBackdrop(backdrop.Shape), mixing); // It mixes as what it reads
        }
    }

    // It is drawn like a picture image, and then shown with a pipeline of its own. The matrix around it cannot give it a perspective, so a flat one has no page.
    private void AddPlane(Picture picture, in PictureContent content, in PicturePlane plane, ColorMixing mixing)
    {
        var effects = content.GetPlaneLayer(plane).Style.Effects;
        if (plane.Options.Scale is not null || !PlaneMath.TryGetFlatMatrix(plane.Transform, out _))
        {
            if (mixing.BlendSpace.IsDisplayP3())
            {
                HasDisplayP3Planes = true;
            }
            else
            {
                HasPlanes = true;
            }
            mixing = AddPage(mixing.BlendSpace, effects);
        }
        else if ((effects & (PictureEffects.Blends | PictureEffects.HasBackdrop)) != 0)
        {
            Pages.Add(mixing);
        }
        Add(picture, mixing, plane.LayerIndex);
    }

    // A space with several children can split any child into a seamless plane component, rasterizing flat children into clipped pages.
    private void AddSpace(Picture picture, in PictureContent content, in PictureSpace space, ColorMixing mixing)
    {
        ref readonly var spaceLayer = ref content.GetSpaceLayer(space);
        var spaceContent = content.GetContent(spaceLayer);
        var children = content.GetSpaceChildren(space);
        var canSplit = children.Length > 1;
        if (canSplit)
        {
            if (mixing.BlendSpace.IsDisplayP3())
            {
                HasDisplayP3Spaces = true;
                HasDisplayP3Planes = true;
            }
            else
            {
                HasSpaces = true;
                HasPlanes = true;
            }
            Pages.Add(mixing);
        }
        for (var i = 0; i < children.Length; i++)
        {
            ref readonly var child = ref children[i];
            if (child.IsExplicitPlane)
            {
                ref readonly var plane = ref spaceContent.GetPlane(spaceContent.Commands[child.FirstCommand]);
                AddPlane(picture, spaceContent, plane, mixing);
                if (canSplit && plane.Options.Scale is null && PlaneMath.TryGetFlatMatrix(plane.Transform, out _))
                {
                    var effects = spaceContent.GetPlaneLayer(plane).Style.Effects;
                    Pages.Add(mixing);
                    HasConvertedPage |= mixing.BlendSpace.IsEncoded() || (effects & PictureEffects.Blends) != 0;
                }
            }
            else
            {
                var childContent = content.GetSpaceChildContent(space, child);
                if (canSplit || (child.Effects & (PictureEffects.Blends | PictureEffects.HasBackdrop)) != 0)
                {
                    Pages.Add(mixing);
                    HasConvertedPage |= canSplit && (mixing.BlendSpace.IsEncoded() || (child.Effects & PictureEffects.Blends) != 0);
                }
                Read(picture, childContent, mixing);
            }
        }
    }

    // Its target has the numbers above 1, whatever the one of the frame has.
    private ColorMixing AddPage(BlendSpace blendSpace, PictureEffects effects)
    {
        var mixing = new ColorMixing(blendSpace, IsClipped: false);
        Pages.Add(mixing);
        HasConvertedPage |= blendSpace.IsEncoded() || (effects & PictureEffects.Blends) != 0;
        return mixing;
    }

    private void AddImage(ImageSource? source)
    {
        HasVideos |= source is VideoFrame;
        HasHdrVideos |= source is VideoFrame { Video.Format.EffectivePeakLuminance: not null };
        HasGainMaps |= source is GainMapImage;
        HasRollOffBitmaps |= source is Bitmap { PeakLuminance: not null } || source?.FallbackBitmap is { PeakLuminance: not null };
        if (source is PictureImage image)
        {
            // Without a space of its own, it has the one of the frame, also in another image.
            Add(image.Picture, AddPage(image.BlendSpace?.Normalize() ?? _frameSpace, image.Picture.Effects));
        }
    }

    private void AddFilter(in PictureContent content, in PictureLayerFilter filter, ColorMixing mixing)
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
            Add(picture, mixing);
        }
    }
}
