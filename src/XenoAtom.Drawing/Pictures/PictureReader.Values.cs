// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

public ref partial struct PictureReader
{
    private readonly bool IsClip => _kind is PictureItemKind.ClipRect or PictureItemKind.ClipRoundedRect or PictureItemKind.ClipPath or PictureItemKind.ClipUnion;

    /// <summary>Gets the matrix from this draw or opening scope to the space around it. Each path of a union has its own matrix.</summary>
    /// <exception cref="InvalidOperationException">There is no current item, it is a mark or it ends a scope.</exception>
    public readonly Matrix3x2F64 Transform => _kind switch
    {
        PictureItemKind.None or PictureItemKind.Mark or PictureItemKind.EndMark or PictureItemKind.EndClip
            or PictureItemKind.EndLayer or PictureItemKind.EndSharpEdges or PictureItemKind.EndPlane or PictureItemKind.EndSpace => throw InvalidItem(),
        PictureItemKind.Layer when Command.Kind == PictureCommandKind.Plane => Matrix3x2F64.Identity,
        PictureItemKind.Plane when _separator => Matrix3x2F64.Identity,
        _ => _content.GetTransform(IsClip ? Clip.Transform : Command.Transform),
    };

    /// <summary>Gets the paint of a shape or run, with any opacity folded into it.</summary>
    /// <exception cref="InvalidOperationException">The item has no paint.</exception>
    public readonly Paint Paint
    {
        get
        {
            if (_kind is not (PictureItemKind.FillRect or PictureItemKind.FillRoundedRect or PictureItemKind.FillEllipse or PictureItemKind.Fill
                or PictureItemKind.StrokeRect or PictureItemKind.StrokeRoundedRect or PictureItemKind.StrokeEllipse or PictureItemKind.StrokeLine
                or PictureItemKind.Stroke or PictureItemKind.Glyphs))
            {
                throw InvalidItem();
            }
            return Command.HasSource ? new Paint(_content.GetSource(Command)).MultiplyOpacity(Command.Opacity) : new Paint(Command.Color);
        }
    }

    /// <summary>Gets the stroke, including its dashes.</summary>
    /// <exception cref="InvalidOperationException">The item is not a stroke.</exception>
    public readonly Stroke Stroke => _kind is PictureItemKind.StrokeRect or PictureItemKind.StrokeRoundedRect or PictureItemKind.StrokeEllipse
        or PictureItemKind.StrokeLine or PictureItemKind.Stroke ? _content.GetStroke(Command.Stroke) : throw InvalidItem();

    /// <summary>Gets the rectangle of a fill, stroke or clip, or the bounds of an ellipse.</summary>
    /// <exception cref="InvalidOperationException">The item has no rectangle.</exception>
    public readonly RectF64 Rect => _kind switch
    {
        // Moving a layer can empty a clip's bounds while its rectangle and draws remain.
        PictureItemKind.ClipRect => Clip.Kind == PictureClipKind.None ? default : _content.GetRect(Clip.Shape),
        PictureItemKind.FillRect or PictureItemKind.StrokeRect or PictureItemKind.FillEllipse or PictureItemKind.StrokeEllipse => _content.GetRect(Command.Shape),
        _ => throw InvalidItem(),
    };

    /// <summary>Gets a rounded rectangle, the shape that casts a shadow or the area of a backdrop.</summary>
    /// <exception cref="InvalidOperationException">The item has no rounded rectangle.</exception>
    public readonly RoundedRectF64 RoundedRect => _kind switch
    {
        PictureItemKind.ClipRoundedRect => _content.GetRoundedRect(Clip.ShapeKind, Clip.Shape),
        PictureItemKind.FillRoundedRect or PictureItemKind.StrokeRoundedRect => _content.GetRoundedRect(Command.Kind, Command.Shape),
        PictureItemKind.Shadow when !IsInnerShadow => _content.GetShadow(Command.Shape).Source,
        PictureItemKind.Shadow or PictureItemKind.Backdrop => GetArea(_content, Command),
        _ => throw InvalidItem(),
    };

    private static RoundedRectF64 GetArea(in PictureContent content, in PictureCommand command)
    {
        ref readonly var clip = ref content.GetClip(command.Clip);
        return content.GetRoundedRect(clip.ShapeKind, clip.Shape);
    }

    /// <summary>Gets the start of a line.</summary>
    /// <exception cref="InvalidOperationException">The item is not a line.</exception>
    public readonly PointF64 From => _kind == PictureItemKind.StrokeLine ? _content.GetLine(Command.Shape).From : throw InvalidItem();

    /// <summary>Gets the end of a line.</summary>
    /// <exception cref="InvalidOperationException">The item is not a line.</exception>
    public readonly PointF64 To => _kind == PictureItemKind.StrokeLine ? _content.GetLine(Command.Shape).To : throw InvalidItem();

    /// <summary>Gets the path of a fill, stroke or single clip. A matrix applied to the path alone is already in its points.</summary>
    /// <exception cref="InvalidOperationException">The item has no single path.</exception>
    public readonly GeometryPath Path => (GeometryPath)_content.Objects[_kind switch
    {
        PictureItemKind.ClipPath => Clip.Shape,
        PictureItemKind.Fill or PictureItemKind.Stroke => Command.Shape,
        _ => throw InvalidItem(),
    }];

    /// <summary>Gets the fill rule of a path or a clip by one path.</summary>
    /// <exception cref="InvalidOperationException">The item has no fill rule.</exception>
    public readonly FillRule FillRule => _kind switch
    {
        PictureItemKind.ClipPath => Clip.FillRule,
        PictureItemKind.Fill => Command.FillRule,
        _ => throw InvalidItem(),
    };

    /// <summary>Gets whether the clip hides its inside. A union always shows its inside.</summary>
    /// <exception cref="InvalidOperationException">The item does not start a clip.</exception>
    public readonly bool IsClipOut => IsClip ? Clip.Kind != PictureClipKind.Inside : throw InvalidItem();

    /// <summary>Gets how many paths make up this union.</summary>
    /// <exception cref="InvalidOperationException">The item is not a union.</exception>
    public readonly int ClipShapeCount => _kind == PictureItemKind.ClipUnion ? _content.GetPathCount(Clip) : throw InvalidItem();

    /// <summary>Gets one path of this union with its own rule and matrix.</summary>
    /// <param name="index">Its zero-based index.</param>
    /// <returns>The shape. Its <see cref="ClipShape.Path"/> is always set.</returns>
    /// <exception cref="InvalidOperationException">The item is not a union.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The index is outside the union.</exception>
    public readonly ClipShape GetClipShape(int index)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)index, (uint)ClipShapeCount, nameof(index));
        var (path, rule, matrix) = _content.GetPath(Clip.Shape, index);
        return new ClipShape(path.Object!) { FillRule = rule, Transform = matrix }; // Finish gives each copied path an object.
    }

    /// <summary>Gets the nested picture, which can be read separately.</summary>
    /// <exception cref="InvalidOperationException">The item is not a picture.</exception>
    public readonly Picture Picture => _kind == PictureItemKind.Picture ? _content.GetPicture(Command) : throw InvalidItem();

    /// <summary>Gets the limit for the work of the nested picture, or null if it has none: see <see cref="PictureRecorder.Draw(Picture, long, in Matrix3x2F64)"/>.</summary>
    /// <exception cref="InvalidOperationException">The item is not a picture.</exception>
    public readonly long? MaxWork => _kind != PictureItemKind.Picture ? throw InvalidItem() : Command.MaxWork is > 0 and var limit ? limit : null;

    /// <summary>Gets the run, including its text and clusters if supplied.</summary>
    /// <exception cref="InvalidOperationException">The item is not a run.</exception>
    public readonly GlyphRun Glyphs => _kind == PictureItemKind.Glyphs ? (GlyphRun)_content.Objects[Command.Shape] : throw InvalidItem();

    /// <summary>Gets how to draw the glyphs.</summary>
    /// <exception cref="InvalidOperationException">The item is not a run.</exception>
    public readonly GlyphOptions GlyphOptions => _kind == PictureItemKind.Glyphs ? Command.GlyphOptions : throw InvalidItem();

    /// <summary>Gets the image itself. A slot stays a slot even while empty.</summary>
    /// <exception cref="InvalidOperationException">The item is not an image.</exception>
    public readonly ImageSource Image => _kind == PictureItemKind.Image ? _content.GetImage(Command) : throw InvalidItem();

    /// <summary>Gets where to draw the image.</summary>
    /// <exception cref="InvalidOperationException">The item is not an image.</exception>
    public readonly RectF64 Destination => _kind == PictureItemKind.Image ? _content.GetRect(Command.Shape) : throw InvalidItem();

    /// <summary>Gets the options with the source rectangle filled in and the center of nine parts cut to that rectangle.</summary>
    /// <exception cref="InvalidOperationException">The item is not an image.</exception>
    public readonly ImageOptions ImageOptions
    {
        get
        {
            if (_kind != PictureItemKind.Image)
            {
                throw InvalidItem();
            }
            var parts = Command.Kind == PictureCommandKind.ImageInParts;
            return new()
            {
                Source = _content.GetImageRects(Command.Shape).Source,
                Filter = Command.Filter,
                Opacity = Command.Opacity,
                TintColor = Command.HasTint ? _content.GetTint(Command) : null,
                ReadsBesideSource = Command.ReadsBesideSource,
                MaxHeadroom = _content.GetMaxHeadroom(Command),
                NineSliceCenter = parts ? _content.GetRect(Command.Shape + 8) : null,
                NineSlicePixelsPerUnit = parts ? _content.Numbers[Command.Shape + 12] : 1,
            };
        }
    }

    /// <summary>Gets the shadow. For an outer shadow the offset and spread are already in <see cref="RoundedRect"/>.</summary>
    /// <exception cref="InvalidOperationException">The item is not a shadow.</exception>
    public readonly Shadow Shadow
    {
        get
        {
            if (_kind != PictureItemKind.Shadow)
            {
                throw InvalidItem();
            }
            var numbers = _content.Numbers[Command.Shape..];
            var inner = IsInnerShadow;
            return new()
            {
                Color = Command.Color,
                IsInner = inner,
                Blur = Math.Max(double.Epsilon, 2 * Math.Abs(numbers[16])), // A positive blur can round to a zero deviation.
                Offset = inner ? new(numbers[17], numbers[18]) : default,
                Spread = inner ? numbers[19] : 0,
            };
        }
    }

    /// <summary>Gets the blur and color change of a short backdrop.</summary>
    /// <exception cref="InvalidOperationException">The item is not a short backdrop.</exception>
    public readonly Backdrop Backdrop
    {
        get
        {
            if (_kind != PictureItemKind.Backdrop)
            {
                throw InvalidItem();
            }
            var filter = _content.GetBackdrop(Command.Shape);
            return new() { Blur = 2 * filter.Deviation, BlurQuality = filter.BlurQuality, ColorMatrix = filter.Matrix > 0 ? _content.GetColorMatrix(filter) : null };
        }
    }

    /// <summary>Gets the projection from the plane, applied before <see cref="Transform"/>.</summary>
    /// <exception cref="InvalidOperationException">The item does not start a plane.</exception>
    public readonly Matrix4x4F64 PlaneTransform => _kind != PictureItemKind.Plane ? throw InvalidItem()
        : _separator ? Matrix4x4F64.Identity : _content.GetPlane(Command).Transform;

    /// <summary>Gets how to draw the plane.</summary>
    /// <exception cref="InvalidOperationException">The item does not start a plane.</exception>
    public readonly PlaneOptions PlaneOptions => _kind != PictureItemKind.Plane ? throw InvalidItem()
        : _separator ? default : _content.GetPlane(Command).Options;

    /// <summary>Gets the options of the layer, including the original filters. Apply <see cref="ReadFilterChanges"/> to them.</summary>
    /// <exception cref="InvalidOperationException">The item does not start a layer.</exception>
    public readonly LayerOptions LayerOptions
    {
        get
        {
            var (filter, backdrop, area) = GetFilters();
            var folded = Command.Kind is PictureCommandKind.Backdrop or PictureCommandKind.Plane;
            var style = folded ? default : _content.GetLayer(Command).Style;
            return new()
            {
                Opacity = folded ? 1 : Command.Opacity,
                BlendMode = style.BlendMode,
                BlendSpace = style.BlendSpace,
                IsOpenToBackdrops = style.IsOpen,
                IsCutOnce = (style.Effects & PictureEffects.IsCutOnce) != 0,
                IsSeamless = style.IsSeamless,
                IsLuminanceMask = filter.IsLuminanceMask,
                Blur = 2 * filter.Deviation,
                BlurQuality = filter.BlurQuality,
                TintColor = filter.Color,
                ColorMatrix = filter.Matrix > 0 ? _content.GetColorMatrix(filter) : null,
                Filter = filter.HasGraph ? _content.GetFilterGraph(filter, out _).Nodes[^1].Step : null,
                BackdropFilter = backdrop.HasGraph ? _content.GetFilterGraph(backdrop, out _).Nodes[^1].Step : null,
                BackdropArea = area,
            };
        }
    }

    /// <summary>Reads the effective changes to both filters of this layer. A shared change occurs once.</summary>
    /// <returns>A reader before the first change.</returns>
    /// <exception cref="InvalidOperationException">The item does not start a layer.</exception>
    public readonly FilterChangeReader ReadFilterChanges()
    {
        var (filter, backdrop, _) = GetFilters();
        return new FilterChangeReader(_content, filter, backdrop);
    }

    private readonly (PictureLayerFilter Filter, PictureLayerFilter Backdrop, RoundedRectF64? Area) GetFilters()
    {
        if (_kind != PictureItemKind.Layer)
        {
            throw InvalidItem();
        }
        if (Command.Kind == PictureCommandKind.Backdrop)
        {
            return (default, _content.GetBackdrop(Command.Shape), GetArea(_content, Command));
        }
        if (Command.Kind == PictureCommandKind.Plane)
        {
            return default;
        }
        ref readonly var layer = ref _content.GetLayer(Command);
        return _content.TryGetBackdropOfLayer(layer, out var backdrop)
            ? (layer.Style.Filter, _content.GetBackdrop(backdrop.Shape), GetArea(_content.GetContent(layer), backdrop))
            : (layer.Style.Filter, default, null);
    }
}
