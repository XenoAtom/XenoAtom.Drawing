// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Collections;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>Turns the commands of a picture into what the shaders read. It knows no object of the GPU.</summary>
/// <param name="tiler">What makes the tiles.</param>
internal sealed class FrameBuilder(PathTiler tiler)
{
    private readonly PathTiler _tiler = tiler;
    private readonly TileList _tiles = new();
    private Rect32 _view;

    public UnsafeList<GpuInstance> Instances = new();
    public UnsafeList<GpuDraw> Draws = new();
    public UnsafeList<GpuClip> Clips = new();

    public ReadOnlySpan<TileEdge> Edges => _tiles.Edges.AsSpan();

    /// <summary>Builds a frame.</summary>
    /// <param name="content">What to draw.</param>
    /// <param name="matrix">Moves the picture to pixels.</param>
    /// <param name="view">The pixels of the target.</param>
    public void Build(in PictureContent content, in Matrix3x2F64 matrix, Rect32 view)
    {
        Instances.Clear();
        Draws.Clear();
        Clips.Clear();
        _tiles.Clear();
        _view = view;
        Clips.Add(new(view));
        Add(content, matrix, 0, view);
    }

    private void Add(in PictureContent content, in Matrix3x2F64 matrix, int outerClip, RectF64 outerRect)
    {
        foreach (ref readonly var command in content.Commands)
        {
            var transform = command.Transform == 0 ? matrix : content.GetTransform(command.Transform) * matrix;
            switch (command.Kind)
            {
                case PictureCommandKind.Path:
                    AddPath((GeometryPath)content.Objects[command.Shape], content, command, transform, outerClip);
                    break;
                case PictureCommandKind.Picture:
                    Add(((Picture)content.Objects[command.Shape]).Content, transform, outerClip, outerRect);
                    break;
            }
        }
    }

    private void AddPath(GeometryPath path, in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        var firstEdge = 0; // The list continues
        _tiles.Tiles.Clear();
        _tiles.Spans.Clear();
        Point32 origin;
        if (command.Stroke == 0)
        {
            _tiler.TryAdd(path, command.FillRule, transform, _view, _tiles, out origin);
        }
        else
        {
            _tiler.TryAdd(path, content.GetStroke(command.Stroke), transform, _view, _tiles, out origin);
        }

        var draw = Draws.Count;
        Draws.Add(new(command.Color.ToPremultiplied(), origin, clip));
        var spans = _tiles.Spans.AsSpan();
        var tiles = _tiles.Tiles.AsSpan();
        var count = Instances.Count;
        Instances.UnsafeSetCount(count + spans.Length + tiles.Length);
        var instances = Instances.AsSpan()[count..];
        for (var i = 0; i < spans.Length; i++)
        {
            const int size = TileBuilder.TileSize;
            ref readonly var span = ref spans[i];
            instances[i] = GpuInstance.CreateSolid(span.Column * size, span.Row * size, span.Width * size, size, draw);
        }
        instances = instances[spans.Length..];
        for (var i = 0; i < tiles.Length; i++)
        {
            instances[i] = GpuInstance.CreateTile(tiles[i], command.Stroke == 0 ? command.FillRule : FillRule.NonZero, firstEdge, draw);
        }
    }
}
