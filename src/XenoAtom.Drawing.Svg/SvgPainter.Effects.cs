// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Svg;

// Clips, masks and patterns.
internal sealed partial class SvgPainter
{
    /// <summary>How many tiles a pattern can draw one by one.</summary>
    private const int MaxTiles = 10_000;

    /// <summary>The clips, masks, patterns and markers whose content is being drawn, to find those that contain themselves.</summary>
    private OpenElement? _open;

    /// <summary>Draws something in the clip that a node has.</summary>
    /// <param name="node">The node, whose bounds a clip can use.</param>
    /// <param name="owner">The style that has the link.</param>
    /// <param name="link">The property <c>clip-path</c> of the node, or of its clip.</param>
    /// <param name="matrix">The matrix of the space of the node.</param>
    /// <param name="draw">Draws what is cut.</param>
    private void DrawClipped(SvgNode node, SvgStyle? owner, string link, Matrix3x2F64 matrix, Action draw)
    {
        if (owner is not null && link != "none" && !SvgClipShape.IsLink(link))
        {
            SvgClipShape.TryRead(link, owner, GetBox, out var path, out var rule);
            using var clip = recorder.Clip(path, rule, matrix);
            draw();
            return;
        }
        if (link != "none" && !SvgText.TryParseLink(link, out _, out _))
        {
            owner?.Omit("a clip in another file");
        }
        if (!TryOpen(link, "clipPath", null, out var element, out var open))
        {
            draw();
            return;
        }

        using var level = _context.Enter();
        var style = reader.GetStyle(element);
        var isRelative = element["clipPathUnits"] == "objectBoundingBox";
        var space = GetUnits(isRelative, node) * SvgReader.GetTransform(style, node.Viewport) * matrix;
        var shapes = reader.ReadClip(element, node.Viewport);
        var outside = _open;
        With(open, () => DrawClipped(node, style, SvgClipShape.GetText(style), matrix, () =>
        {
            var parts = new List<ClipShape>();
            if (shapes.TrueForAll(shape => TryAddShapes(shape, Matrix3x2F64.Identity, parts)))
            {
                using var clip = recorder.Clip([.. parts], space);
                With(outside, draw);
                return;
            }

            // One of the shapes has a clip of its own. So they are a mask
            DrawMasked(() => With(outside, draw), new LayerOptions { BlendMode = BlendMode.DestinationIn }, () =>
            {
                foreach (var shape in shapes)
                {
                    DrawClipShape(shape, space);
                }
            });
        }));

        RectF64 GetBox(string name) => name switch
        {
            "fill-box" => node.GetBounds(_context) ?? default,
            "view-box" => new(PointF64.Zero, node.Viewport),
            _ => reader.GetStrokeBox(node),
        };
    }

    private static bool TryAddShapes(SvgNode node, Matrix3x2F64 matrix, List<ClipShape> shapes)
    {
        if (!node.IsPiece && node.Style is { } owner && SvgClipShape.GetText(owner) != "none")
        {
            return false;
        }
        var space = node.Transform * matrix;
        if (node is { Path: { } path, Style: { } style } && IsVisible(style))
        {
            shapes.Add(new(path) { FillRule = GetRule(node, style, "clip-rule"), Transform = space });
        }
        foreach (var child in node.Children)
        {
            if (!TryAddShapes(child, space, shapes))
            {
                return false;
            }
        }
        return true;
    }

    private void DrawClipShape(SvgNode node, Matrix3x2F64 matrix)
    {
        using var level = _context.Enter();
        _context.Spend(SvgContext.StepsOfElement);
        var space = node.Transform * matrix;
        DrawClipped(node, node.Style, node.IsPiece || node.Style is null ? "none" : SvgClipShape.GetText(node.Style), space, () =>
        {
            if (node is { Path: { } path, Style: { } style } && IsVisible(style))
            {
                recorder.Fill(path, GetRule(node, style, "clip-rule"), Colors.Black, space);
            }
            foreach (var child in node.Children)
            {
                DrawClipShape(child, space);
            }
        });
    }

    /// <summary>Draws something with the mask that a node has.</summary>
    /// <param name="node">The node, whose bounds a mask can use.</param>
    /// <param name="link">The property <c>mask</c> of the node, or of its mask.</param>
    /// <param name="matrix">The matrix of the space of the node.</param>
    /// <param name="draw">Draws what is masked.</param>
    private void DrawMasked(SvgNode node, string link, Matrix3x2F64 matrix, Action draw)
    {
        if (!TryOpen(link, "mask", node.Style, out var element, out var open))
        {
            draw();
            return;
        }

        using var level = _context.Enter();
        var style = reader.GetStyle(element);
        var isRelative = element["maskUnits"] != "userSpaceOnUse";
        var viewport = isRelative ? new SizeF64(1, 1) : node.Viewport;
        double Get(string name, double whole, double share) => SvgReader.GetLength(element, style, name, whole) ?? share * whole;
        var region = RectF64.FromSize(Get("x", viewport.Width, -0.1), Get("y", viewport.Height, -0.1), Get("width", viewport.Width, 1.2), Get("height", viewport.Height, 1.2));
        var regionSpace = GetUnits(isRelative, node) * matrix;
        var space = GetUnits(element["maskContentUnits"] == "objectBoundingBox", node) * matrix;
        DrawMasked(draw, GetMaskOptions(style), () => With(open, () => DrawMasked(node, style.GetText("mask"), matrix, () =>
        {
            using var clip = recorder.Clip(region, regionSpace);
            foreach (var child in reader.ReadChildren(element, style, node.Viewport))
            {
                Draw(child, space);
            }
        })));
    }

    private static LayerOptions GetMaskOptions(SvgStyle style)
    {
        var options = new LayerOptions { BlendMode = BlendMode.DestinationIn };
        if (style.GetWord("mask-type", "luminance", "alpha") == "alpha")
        {
            return options;
        }
        if (style.GetWord("color-interpolation", "sRGB", "auto", "linearRGB") != "linearRGB")
        {
            return options with { IsLuminanceMask = true };
        }

        // The layer would take the numbers that the frame mixes, and those are usually not linear. The matrix does not count the alpha, so that comes after it
        var luminance = new ColorMatrixFilter(ColorMatrix.LuminanceToAlpha) { BlendSpace = BlendSpace.Linear };
        return options with { Filter = new BlendFilter(BlendMode.SourceIn, LayerFilter.Source) { Input = luminance } };
    }

    /// <summary>Draws something, and keeps it where a mask is.</summary>
    private void DrawMasked(Action draw, LayerOptions options, Action drawMask)
    {
        using var group = recorder.Layer(1);
        draw();
        using var mask = recorder.Layer(options);
        drawMask();
    }

    /// <summary>Reads what a pattern repeats, or <c>null</c> if it cannot be drawn.</summary>
    /// <param name="element">The pattern.</param>
    /// <param name="node">The shape that has it.</param>
    private PatternTile? ReadPattern(SvgElement element, SvgNode node)
    {
        var chain = reader.GetChain(element, "pattern");
        var isRelative = IsRelative(chain, "patternUnits", true);
        if ((isRelative && node.PaintBounds is not { Width: > 0, Height: > 0 }) || Contains(_open, element) || chain.Find(static item => item.Elements.Any()) is not { } source)
        {
            return null;
        }
        var style = reader.GetStyle(element);
        var viewport = isRelative ? new SizeF64(1, 1) : node.Viewport;
        double Get(string name, double whole) => GetFirst<double?>(chain, name, text => SvgText.TryParseLength(text, style, whole, out var value) ? value : null) ?? 0;
        var area = GetUnits(isRelative, node).TransformBounds(RectF64.FromSize(Get("x", viewport.Width), Get("y", viewport.Height), Get("width", viewport.Width), Get("height", viewport.Height)));
        var transform = GetTransform(chain, "patternTransform", style, node.Viewport);
        if (area.IsEmpty || !SvgReader.IsFinite(area) || !transform.TryInvert(out _))
        {
            return null;
        }

        RectF64? viewBox = null;
        for (var i = 0; i < chain.Count && viewBox is null; i++)
        {
            viewBox = SvgReader.GetViewBox(chain[i]);
        }
        if (viewBox is { } box)
        {
            return box.IsEmpty ? null : new(element, source, area, transform, SvgReader.FitViewBox(element, box, area, GetFirst(chain, "preserveAspectRatio", text => text)), box.Size);
        }
        var scale = IsRelative(chain, "patternContentUnits", false) ? node.GetBounds(_context)?.Size ?? default : new(1, 1);
        return new(element, source, area, transform, Matrix3x2F64.CreateScale(scale.Width, scale.Height) * Matrix3x2F64.CreateTranslation((SizeF64)area.TopLeft), node.Viewport);
    }

    /// <summary>
    /// Fills a shape or its line with a pattern. Its tile is a picture that repeats as an image. If the shape sees only one tile, or if something reaches out
    /// of the tiles, they are drawn themselves, and the shape cuts them.
    /// </summary>
    /// <param name="pattern">The pattern.</param>
    /// <param name="path">The path of the shape.</param>
    /// <param name="stroke">The line, or <c>null</c> to fill the shape.</param>
    /// <param name="rule">What is inside of the shape.</param>
    /// <param name="opacity">The opacity of the paint.</param>
    /// <param name="matrix">The matrix of the shape.</param>
    private void DrawPattern(PatternTile pattern, GeometryPath path, Stroke? stroke, FillRule rule, double opacity, Matrix3x2F64 matrix)
    {
        var (element, source, tile, transform, content, size) = pattern;
        var style = reader.GetStyle(element);
        var toTarget = transform * matrix * toPixels;
        if (!toTarget.IsFinite || !transform.TryInvert(out var inverse))
        {
            return;
        }

        // Which tiles the shape can see. A line reaches out of the path by its miters or its square ends
        var reach = stroke is { } line ? line.Width / 2 * Math.Max(line.Join == LineJoin.Miter ? line.MiterLimit : 1, Math.Sqrt(2)) : 0;
        var covered = inverse.TransformBounds(new(path.Bounds.TopLeft - new SizeF64(reach, reach), path.Bounds.BottomRight + new SizeF64(reach, reach)));
        const double error = 1e-6;
        var (left, right) = (Math.Floor((covered.Left - tile.Left) / tile.Width + error), Math.Ceiling((covered.Right - tile.Left) / tile.Width - error));
        var (top, bottom) = (Math.Floor((covered.Top - tile.Top) / tile.Height + error), Math.Ceiling((covered.Bottom - tile.Top) / tile.Height - error));
        var (columns, rows) = (right - left, bottom - top);
        if (columns < 1 || rows < 1)
        {
            return;
        }
        var isCut = SvgReader.ClipsContent(style);
        if (isCut && !(columns * rows <= 1))
        {
            if (GetTileImage(new(element, tile, GetTilePixels(tile, toTarget), content, size), source) is not { } image)
            {
                style.Omit("a pattern that is too large");
                return;
            }
            var paint = ((Paint)new ImagePattern(image)
            {
                TileX = ImageTile.Repeat,
                TileY = ImageTile.Repeat,
                Transform = Matrix3x2F64.CreateFromRects(new(0, 0, image.Size.Width, image.Size.Height), tile) * transform,
            }).MultiplyOpacity(opacity);
            if (stroke is { } outline)
            {
                recorder.Stroke(path, outline, paint, matrix);
            }
            else
            {
                recorder.Fill(path, rule, paint, matrix);
            }
            return;
        }
        if (!(columns * rows <= MaxTiles))
        {
            style.Omit("a pattern with very many tiles that reach into each other");
            return;
        }

        var (picture, steps) = Record(toTarget, new(element, _open), (painter, tileRecorder) => DrawTile(painter, tileRecorder, isCut ? tile : null, source, content, size));
        if (stroke is { } shape)
        {
            DrawMasked(DrawTiles, new LayerOptions { BlendMode = BlendMode.DestinationIn }, () => recorder.Stroke(path, shape, ((Paint)Colors.Black).MultiplyOpacity(opacity), matrix));
            return;
        }
        using var clip = recorder.Clip(path, rule, matrix);
        using var layer = recorder.Layer(opacity);
        DrawTiles();

        void DrawTiles()
        {
            // A tile can be so far away that one more is the same number, so the numbers of the tiles do not count them
            for (var row = 0; row < rows; row++)
            {
                for (var column = 0; column < columns; column++)
                {
                    _context.Spend(16 + steps);
                    recorder.Draw(picture, Matrix3x2F64.CreateTranslation((left + column) * tile.Width, (top + row) * tile.Height) * transform * matrix);
                }
            }
        }
    }

    private void DrawTile(SvgPainter painter, PictureRecorder tileRecorder, RectF64? cut, SvgElement source, Matrix3x2F64 content, SizeF64 viewport)
    {
        using var clip = cut is { } rect ? tileRecorder.Clip(rect) : default;
        foreach (var child in reader.ReadChildren(source, reader.GetStyle(source), viewport))
        {
            painter.Draw(child, content);
        }
    }

    // The image has as many pixels as it covers in the target, so that the target shows its pixels and not a mix with those of its smaller copy.
    private static Size32 GetTilePixels(RectF64 tile, in Matrix3x2F64 toTarget)
    {
        return new(GetPixels(tile.Width, toTarget.M11, toTarget.M12), GetPixels(tile.Height, toTarget.M21, toTarget.M22));

        static int GetPixels(double length, double x, double y) => (int)Math.Clamp(Math.Round(length * Math.Sqrt(x * x + y * y)), 1, 8192);
    }

    /// <summary>Gets the image of a tile, or <c>null</c> if there is no memory left for it. Shapes with the same pattern share it.</summary>
    private PictureImage? GetTileImage(in TileKey key, SvgElement source)
    {
        if (_open is null && reader.Tiles.TryGetValue(key, out var image)) // In something that is open, a pattern can miss a part
        {
            return image;
        }

        // Each one can have half of what is left. A larger one gets fewer pixels
        const int bytesPerPixel = 8;
        var (tile, pixels, limit) = (key.Tile, key.Pixels, _context.ImageBytes / 2 / bytesPerPixel);
        if (limit < 1)
        {
            return null;
        }
        if ((long)pixels.Width * pixels.Height > limit)
        {
            var scale = Math.Sqrt((double)limit / pixels.Width / pixels.Height);
            pixels = new(Math.Max(1, (int)(pixels.Width * scale)), Math.Max(1, (int)(pixels.Height * scale)));
        }
        _context.SpendImageBytes((long)pixels.Width * pixels.Height * bytesPerPixel);

        var (content, viewport) = (key.Content, key.Viewport);
        var (picture, _) = Record(Matrix3x2F64.CreateFromRects(tile, new(0, 0, pixels.Width, pixels.Height)), new(key.Element, _open),
            (painter, tileRecorder) => DrawTile(painter, tileRecorder, tile, source, content, viewport));
        image = new(picture, tile, pixels) { BlendSpace = BlendSpace.EncodedSrgb };
        if (_open is null)
        {
            reader.Tiles.Add(key, image);
        }
        return image;
    }

    /// <summary>Gets the element to which a property links, and the open elements inside of it. A link to nothing, or to an element that is open, does nothing.</summary>
    private bool TryOpen(string link, string name, SvgStyle? owner, out SvgElement element, out OpenElement? open)
    {
        element = null!;
        open = _open;
        if (link.StartsWith("url(", StringComparison.OrdinalIgnoreCase) && !SvgText.TryParseLink(link, out _, out _))
        {
            owner?.Omit($"a {name} in another file");
        }
        if (link == "none" || !SvgText.TryParseLink(link, out var id, out _) || reader.Find(id) is not { IsSvg: true } target || target.Name != name || Contains(_open, target))
        {
            return false;
        }
        element = target;
        open = new(target, _open);
        return true;
    }

    private static bool Contains(OpenElement? open, SvgElement element)
    {
        for (; open is not null; open = open.Outside)
        {
            if (open.Element == element)
            {
                return true;
            }
        }
        return false;
    }

    private void With(OpenElement? open, Action draw)
    {
        var last = _open;
        _open = open;
        draw();
        _open = last;
    }

    /// <summary>Gets the matrix from the bounds of a node, as the square from 0 to 1, to its space.</summary>
    private Matrix3x2F64 GetUnits(bool isRelative, SvgNode node)
        => !isRelative ? Matrix3x2F64.Identity : node.GetBounds(_context) is { } bounds
            ? Matrix3x2F64.CreateScale(bounds.Width, bounds.Height) * Matrix3x2F64.CreateTranslation((SizeF64)bounds.TopLeft) : Matrix3x2F64.CreateScale(0);

    private static bool IsRelative(List<SvgElement> chain, string name, bool initial) => GetFirst<bool?>(chain, name, text => text == "objectBoundingBox" ? true : text == "userSpaceOnUse" ? false : null) ?? initial;

    /// <summary>Gets the rule of a shape. The outlines of glyphs always have the one of their font.</summary>
    private static FillRule GetRule(SvgNode node, SvgStyle style, string name) => !node.IsPiece && style.GetWord(name, "nonzero", "evenodd") == "evenodd" ? FillRule.EvenOdd : FillRule.NonZero;

    internal static bool IsVisible(SvgStyle style) => style.GetWord("visibility", "visible", "hidden", "collapse") == "visible";

    /// <summary>An element whose content is being drawn, with those around it.</summary>
    private sealed record OpenElement(SvgElement Element, OpenElement? Outside);

    /// <summary>What a pattern repeats for a shape.</summary>
    /// <param name="Element">The pattern.</param>
    /// <param name="Source">The one that has its content: itself, or one to which it links.</param>
    /// <param name="Tile">The tile, in the space of the pattern.</param>
    /// <param name="Transform">The matrix from there to the space of the shape.</param>
    /// <param name="Content">The matrix from the elements of the pattern to its space.</param>
    /// <param name="Viewport">What 100 % is for them.</param>
    private sealed record PatternTile(SvgElement Element, SvgElement Source, RectF64 Tile, Matrix3x2F64 Transform, Matrix3x2F64 Content, SizeF64 Viewport);

    /// <summary>What makes the image of a tile.</summary>
    /// <param name="Element">The pattern.</param>
    /// <param name="Tile">The tile, in the space of the pattern.</param>
    /// <param name="Pixels">How many pixels it should have.</param>
    /// <param name="Content">The matrix from the elements of the pattern to its space.</param>
    /// <param name="Viewport">What 100 % is for them.</param>
    internal readonly record struct TileKey(SvgElement Element, RectF64 Tile, Size32 Pixels, Matrix3x2F64 Content, SizeF64 Viewport);
}
