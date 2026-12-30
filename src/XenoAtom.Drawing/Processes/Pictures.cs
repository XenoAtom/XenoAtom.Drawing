// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Collections;
using static XenoAtom.Drawing.MessageResources;
using static XenoAtom.Drawing.PictureItemKind;

namespace XenoAtom.Drawing;

internal static class MessageCommands
{
    internal static bool HasTransform(PictureItemKind kind)
        => kind is not (ClipUnion or Mark or EndMark or EndClip or EndLayer or EndSharpEdges or EndSpace or EndPlane);

    // Includes recording buffers, scope stack and the arrays copied by Finish.
    internal static int Storage(PictureItemKind kind) => kind switch
    {
        Layer or Plane or Space => 4096,
        EndClip or EndLayer or EndMark or EndSpace or EndPlane or EndSharpEdges => 0,
        _ => 1024,
    };
}

public sealed partial class PictureWriter
{
    private void WritePicture(Picture picture)
    {
        var r = picture.Read();
        while (r.MoveNext())
        {
            _out.Byte((byte)r.Kind);
            Charge(MessageCommands.Storage(r.Kind));
            if (MessageCommands.HasTransform(r.Kind))
            {
                _out.Transform(r.Transform);
            }
            switch (r.Kind)
            {
                case FillRect or StrokeRect or FillEllipse or StrokeEllipse:
                    _out.Rect(r.Rect);
                    break;
                case FillRoundedRect or StrokeRoundedRect:
                    _out.Rounded(r.RoundedRect);
                    break;
                case StrokeLine:
                    _out.Point(r.From);
                    _out.Point(r.To);
                    break;
                case Fill or PictureItemKind.Stroke:
                    Ref(r.Path);
                    if (r.Kind == Fill)
                    {
                        WriteRule(r.FillRule);
                    }
                    break;
                case Glyphs:
                    Ref(r.Glyphs);
                    _out.Flag(r.GlyphOptions.IsGray);
                    _out.Flag(r.GlyphOptions.IsExact);
                    break;
                case PictureItemKind.Picture:
                    Ref(r.Picture);
                    _out.Optional(r.MaxWork);
                    continue;
                case Image:
                    Ref(r.Image);
                    _out.Rect(r.Destination);
                    var options = r.ImageOptions;
                    _out.Optional(options.Source);
                    _out.Flag(options.ReadsBesideSource);
                    _out.Optional(options.NineSliceCenter);
                    _out.Number(options.NineSlicePixelsPerUnit);
                    _out.Byte((byte)options.Filter);
                    _out.Number(options.Opacity);
                    _out.Optional(options.TintColor);
                    _out.Optional(options.MaxHeadroom);
                    continue;
                case PictureItemKind.Shadow:
                    var shadow = r.Shadow;
                    _out.Rounded(r.RoundedRect);
                    _out.Color(shadow.Color);
                    _out.Size(shadow.Offset);
                    _out.Number(shadow.Blur);
                    _out.Number(shadow.Spread);
                    _out.Flag(shadow.IsInner);
                    continue;
                case PictureItemKind.Backdrop:
                    _out.Rounded(r.RoundedRect);
                    _out.Number(r.Backdrop.Blur);
                    _out.Flag(r.Backdrop.BlurQuality.HasValue);
                    if (r.Backdrop.BlurQuality is { } backdropQuality)
                    {
                        _out.Byte((byte)backdropQuality);
                    }
                    _out.Optional(r.Backdrop.ColorMatrix);
                    continue;
                case ClipRect or ClipRoundedRect or ClipPath:
                    _out.Flag(r.IsClipOut);
                    if (r.Kind == ClipRect)
                    {
                        _out.Rect(r.Rect);
                    }
                    else if (r.Kind == ClipRoundedRect)
                    {
                        _out.Rounded(r.RoundedRect);
                    }
                    else
                    {
                        Ref(r.Path);
                        WriteRule(r.FillRule);
                    }
                    continue;
                case ClipUnion:
                    var count = r.ClipShapeCount;
                    Charge(512L * count);
                    _out.Int(count);
                    for (var i = 0; i < count; i++)
                    {
                        var shape = r.GetClipShape(i);
                        Ref(shape.Path);
                        WriteRule(shape.FillRule);
                        _out.Transform(shape.Transform);
                    }
                    continue;
                case Layer:
                    WriteLayer(r);
                    continue;
                case Plane:
                    var m = r.PlaneTransform;
                    _out.Number(m.M11);
                    _out.Number(m.M12);
                    _out.Number(m.M13);
                    _out.Number(m.M14);
                    _out.Number(m.M21);
                    _out.Number(m.M22);
                    _out.Number(m.M23);
                    _out.Number(m.M24);
                    _out.Number(m.M31);
                    _out.Number(m.M32);
                    _out.Number(m.M33);
                    _out.Number(m.M34);
                    _out.Number(m.M41);
                    _out.Number(m.M42);
                    _out.Number(m.M43);
                    _out.Number(m.M44);
                    _out.Flag(r.PlaneOptions.IsBackHidden);
                    _out.Optional(r.PlaneOptions.Scale);
                    continue;
                case Mark or EndMark:
                    _out.Int(r.MarkId);
                    continue;
                case Space or PictureItemKind.SharpEdges or EndLayer or EndClip or EndSpace or EndPlane or EndSharpEdges:
                    continue;
                default:
                    throw new NotSupportedException($"Unknown picture item {r.Kind}.");
            }
            if (r.Kind is StrokeRect or StrokeRoundedRect or StrokeEllipse or StrokeLine or PictureItemKind.Stroke)
            {
                WriteStroke(r.Stroke);
            }
            var paint = r.Paint;
            Ref(paint.Source);
            _out.Color(paint.Color);
        }
        _out.Byte((byte)None);
    }

    private void WriteRule(FillRule rule) => _out.Byte(rule == FillRule.EvenOdd ? (byte)1 : (byte)0);

    private void WriteLayer(PictureReader reader)
    {
        var layer = reader.LayerOptions;
        _out.Number(layer.Opacity);
        _out.Byte((byte)layer.BlendMode);
        _out.Flag(layer.BlendSpace.HasValue);
        if (layer.BlendSpace is { } space)
        {
            _out.Byte((byte)space);
        }
        _out.Flag(layer.IsSeamless);
        _out.Flag(layer.IsCutOnce);
        _out.Flag(layer.IsOpenToBackdrops);
        _out.Flag(layer.IsLuminanceMask);
        _out.Number(layer.Blur);
        _out.Flag(layer.BlurQuality.HasValue);
        if (layer.BlurQuality is { } layerQuality)
        {
            _out.Byte((byte)layerQuality);
        }
        _out.Optional(layer.ColorMatrix);
        _out.Optional(layer.TintColor);
        Ref(layer.Filter);
        Ref(layer.BackdropFilter);
        if (!_discover)
        {
            if (layer.Filter is { } filter)
            {
                Charge(1024L * KnownSteps(filter));
            }
            if (layer.BackdropFilter is { } backdrop)
            {
                Charge(1024L * KnownSteps(backdrop));
            }
        }
        _out.Flag(layer.BackdropArea.HasValue);
        if (layer.BackdropArea is { } area)
        {
            _out.Rounded(area);
        }
        var changes = reader.ReadFilterChanges();
        while (changes.MoveNext())
        {
            _out.Flag(true);
            Charge(1024);
            WriteChange(changes.Current);
        }
        _out.Flag(false);
    }

    private int KnownSteps(LayerFilter filter)
        => Known(filter)?.FilterSteps ?? throw new InvalidOperationException("Missing filter.");
}

public sealed partial class PictureLoader
{
    private PictureRecorder? _recorder;

    private readonly record struct OpenScope(PictureItemKind End, int MarkId, RecordingScope Scope, long FirstTransform = -1);

    private UnsafeList<OpenScope> _scopes = new();

    private UnsafeList<FilterChange> _filterChanges = new();

    private UnsafeList<ClipShape> _clipShapes = new();

    private Picture ReadPicture(ref MessageReader input)
    {
        var r = _recorder ??= new PictureRecorder();
        long transforms = 0;
        var spaces = 0;
        while (true)
        {
            var kind = (PictureItemKind)input.Byte();
            if (kind == None)
            {
                Require(_scopes.Count == 0);
                var picture = r.Finish();
                if (picture.IsEmpty)
                {
                    Current.PictureDepth = 0;
                }
                return picture;
            }
            Charge(MessageCommands.Storage(kind));
            var m = MessageCommands.HasTransform(kind) ? input.Transform() : Matrix3x2F64.Identity;
            var firstTransform = transforms;
            // Include the automatic clips and transparent draws of shadows, filters and backdrops.
            transforms += kind switch
            {
                Layer => 6,
                PictureItemKind.Shadow or PictureItemKind.Backdrop => 3,
                EndClip or EndLayer or EndSharpEdges or EndSpace or EndPlane or EndMark or Mark => 0,
                _ => 1,
            };
            switch (kind)
            {
                case FillRect:
                    r.FillRect(input.Rect(), ReadPaint(ref input), m);
                    break;
                case StrokeRect:
                    r.StrokeRect(input.Rect(), ReadStroke(ref input), ReadPaint(ref input), m);
                    break;
                case FillRoundedRect:
                    r.FillRoundedRect(input.Rounded(), ReadPaint(ref input), m);
                    break;
                case StrokeRoundedRect:
                    r.StrokeRoundedRect(input.Rounded(), ReadStroke(ref input), ReadPaint(ref input), m);
                    break;
                case FillEllipse:
                    r.FillEllipse(input.Rect(), ReadPaint(ref input), m);
                    break;
                case StrokeEllipse:
                    r.StrokeEllipse(input.Rect(), ReadStroke(ref input), ReadPaint(ref input), m);
                    break;
                case StrokeLine:
                    r.StrokeLine(input.Point(), input.Point(), ReadStroke(ref input), ReadPaint(ref input), m);
                    break;
                case Fill:
                    r.Fill(Read<GeometryPath>(ref input), (FillRule)input.Tag(1), ReadPaint(ref input), m);
                    break;
                case PictureItemKind.Stroke:
                    r.Stroke(Read<GeometryPath>(ref input), ReadStroke(ref input), ReadPaint(ref input), m);
                    break;
                case PictureItemKind.Picture:
                    var child = Read<Picture>(ref input);
                    if (input.OptionalLong() is { } maxWork)
                    {
                        Require(maxWork > 0);
                        r.Draw(child, maxWork, m);
                    }
                    else
                    {
                        r.Draw(child, m);
                    }
                    break;
                case Glyphs:
                    var glyphs = Read<GlyphRun>(ref input);
                    var glyphOptions = new GlyphOptions { IsGray = input.Flag(), IsExact = input.Flag() };
                    r.DrawGlyphs(glyphs, ReadPaint(ref input), glyphOptions, m);
                    break;
                case Image:
                    r.DrawImage(Read<ImageSource>(ref input), input.Rect(), new ImageOptions
                    {
                        Source = input.OptionalRect(),
                        ReadsBesideSource = input.Flag(),
                        NineSliceCenter = input.OptionalRect(),
                        NineSlicePixelsPerUnit = input.Number(),
                        Filter = (ImageFilter)input.Tag((int)ImageFilter.Pixelated),
                        Opacity = input.Number(),
                        TintColor = input.OptionalColor(),
                        MaxHeadroom = input.OptionalNumber(),
                    }, m);
                    break;
                case PictureItemKind.Shadow:
                    r.DrawShadow(input.Rounded(), new Shadow
                    {
                        Color = input.Color(), Offset = input.Size(), Blur = input.Number(), Spread = input.Number(), IsInner = input.Flag(),
                    }, m);
                    break;
                case PictureItemKind.Backdrop:
                    r.DrawBackdrop(input.Rounded(), new Backdrop
                    {
                        Blur = input.Number(),
                        BlurQuality = input.Flag() ? (BlurQuality)input.Tag((int)BlurQuality.Fast) : null,
                        ColorMatrix = input.OptionalMatrix(),
                    }, m);
                    break;
                case ClipRect:
                    _scopes.Add(new(EndClip, 0, input.Flag() ? r.ClipOut(input.Rect(), m) : r.Clip(input.Rect(), m)));
                    break;
                case ClipRoundedRect:
                    _scopes.Add(new(EndClip, 0, input.Flag() ? r.ClipOut(input.Rounded(), m) : r.Clip(input.Rounded(), m)));
                    break;
                case ClipPath:
                    var outside = input.Flag();
                    var path = Read<GeometryPath>(ref input);
                    var rule = (FillRule)input.Tag(1);
                    _scopes.Add(new(EndClip, 0, outside ? r.ClipOut(path, rule, m) : r.Clip(path, rule, m)));
                    break;
                case ClipUnion:
                    var count = input.Count(6);
                    transforms += count;
                    Charge(512L * count);
                    for (var i = 0; i < count; i++)
                    {
                        _clipShapes.Add(new ClipShape(Read<GeometryPath>(ref input)) { FillRule = (FillRule)input.Tag(1), Transform = input.Transform() });
                    }
                    _scopes.Add(new(EndClip, 0, r.Clip(_clipShapes.AsSpan())));
                    _clipShapes.Clear();
                    break;
                case Layer:
                    _scopes.Add(new(EndLayer, 0, ReadLayer(r, ref input, m), m.IsIdentity ? -1 : firstTransform));
                    break;
                case PictureItemKind.SharpEdges:
                    _scopes.Add(new(EndSharpEdges, 0, r.SharpEdges(m)));
                    break;
                case Space:
                    spaces++;
                    _scopes.Add(new(EndSpace, 0, r.Space(m)));
                    break;
                case Plane:
                    if (spaces != 0)
                    {
                        // Starting a plane can copy every clip of the preceding flat run.
                        _resources.AllowReplay(Current, 2 * r.RecordedBytes);
                    }
                    var plane = new Matrix4x4F64(
                        input.Number(), input.Number(), input.Number(), input.Number(),
                        input.Number(), input.Number(), input.Number(), input.Number(),
                        input.Number(), input.Number(), input.Number(), input.Number(),
                        input.Number(), input.Number(), input.Number(), input.Number());
                    var options = new PlaneOptions { IsBackHidden = input.Flag(), Scale = input.OptionalNumber() };
                    // A flat plane can be recorded as a layer with a transform of its own.
                    _scopes.Add(new(EndPlane, 0, r.Plane(plane, options, m), firstTransform));
                    break;
                case Mark:
                    var id = input.Int();
                    _scopes.Add(new(EndMark, id, r.Mark(id)));
                    break;
                case EndClip or EndLayer or EndSharpEdges or EndSpace or EndPlane or EndMark:
                    Require(_scopes.Count > 0);
                    var (end, mark, scope, first) = _scopes.Pop();
                    Require(end == kind && (end != EndMark || input.Int() == mark));
                    if (first >= 0)
                    {
                        _resources.AllowReplay(Current, r.RecordedBytes + 48 * (transforms - first));
                    }
                    if (end == EndSpace)
                    {
                        spaces--;
                        _resources.AllowReplay(Current, 2 * r.RecordedBytes);
                    }
                    scope.Dispose();
                    break;
                default:
                    throw new InvalidDataException("Unknown picture item.");
            }
        }
    }

    private Paint ReadPaint(ref MessageReader input)
    {
        var source = Optional<PaintSource>(ref input);
        var color = input.Color();
        return source is null ? new Paint(color) : new Paint(source).MultiplyOpacity(color.A);
    }

    private LayerFilter? Graph(ref MessageReader input)
    {
        var id = input.UInt();
        if (id == 0)
        {
            return null;
        }
        var item = Reference(id);
        Require(item.Value is LayerFilter);
        Charge(1024L * item.FilterSteps);
        return (LayerFilter)item.Value;
    }

    private RecordingScope ReadLayer(PictureRecorder recorder, ref MessageReader input, in Matrix3x2F64 transform)
    {
        var layer = new LayerOptions
        {
            Opacity = input.Number(),
            BlendMode = (BlendMode)input.Tag((int)BlendMode.Luminosity),
            BlendSpace = input.Flag() ? (BlendSpace)input.Tag((int)BlendSpace.EncodedDisplayP3) : null,
            IsSeamless = input.Flag(),
            IsCutOnce = input.Flag(),
            IsOpenToBackdrops = input.Flag(),
            IsLuminanceMask = input.Flag(),
            Blur = input.Number(),
            BlurQuality = input.Flag() ? (BlurQuality)input.Tag((int)BlurQuality.Fast) : null,
            ColorMatrix = input.OptionalMatrix(),
            TintColor = input.OptionalColor(),
            Filter = Graph(ref input),
            BackdropFilter = Graph(ref input),
            BackdropArea = input.Flag() ? input.Rounded() : null,
        };
        while (input.Flag())
        {
            Charge(1024);
            _filterChanges.Add(ReadChange(ref input));
        }
        var result = recorder.Layer(layer, _filterChanges.AsSpan(), transform);
        _filterChanges.Clear();
        return result;
    }
}
