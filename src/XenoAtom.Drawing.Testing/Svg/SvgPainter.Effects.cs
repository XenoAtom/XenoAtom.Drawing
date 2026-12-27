using System.Collections.Immutable;
using System.Xml.Linq;

namespace XenoAtom.Drawing.Testing.Svg;

// Clips, masks and patterns.
internal sealed partial class SvgPainter
{
    /// <summary>The clips, masks and patterns whose content is being drawn, to find those that contain themselves.</summary>
    private ImmutableHashSet<XElement> _open = [];

    /// <summary>Draws something in the clip that a node has.</summary>
    /// <param name="node">The node, whose bounds a clip can use.</param>
    /// <param name="link">The property <c>clip-path</c> of the node, or of its clip.</param>
    /// <param name="matrix">The matrix of the space of the node.</param>
    /// <param name="draw">Draws what is cut.</param>
    private void DrawClipped(SvgNode node, string link, Matrix3x2F64 matrix, Action draw)
    {
        if (link != "none" && !SvgText.TryParseLink(link, out _, out _))
        {
            throw new SvgNotSupportedException("shapes of CSS as a clip");
        }
        if (!TryOpen(link, "clipPath", out var element, out var open))
        {
            draw();
            return;
        }

        var style = reader.GetStyle(element);
        var isRelative = (string?)element.Attribute("clipPathUnits") == "objectBoundingBox";
        var space = GetUnits(isRelative, node) * SvgReader.GetTransform(style, "transform", node.Viewport) * matrix;
        var shapes = reader.ReadClip(element, node.Viewport);
        var outside = _open;
        With(open, () => DrawClipped(node, style.GetText("clip-path"), matrix, () =>
        {
            var parts = new List<ClipShape>();
            if (shapes.TrueForAll(shape => TryAddShapes(shape, Matrix3x2F64.Identity, parts)))
            {
                using var clip = recorder.Clip([.. parts], space);
                With(outside, draw);
                return;
            }

            // One of the shapes has a clip of its own. So they are a mask
            DrawMasked(() => With(outside, draw), () =>
            {
                foreach (var shape in shapes)
                {
                    DrawClipShape(shape, space);
                }
            });
        }));
    }

    private static bool TryAddShapes(SvgNode node, Matrix3x2F64 matrix, List<ClipShape> shapes)
    {
        if (!node.IsPiece && node.Style?.GetText("clip-path") is { } link && link != "none")
        {
            return false;
        }
        var space = node.Transform * matrix;
        if (node is { Path: { } path, Style: { } style } && IsVisible(style))
        {
            shapes.Add(new(path) { FillRule = GetRule(node, style, "clip-rule"), Transform = space });
        }
        return node.Children.All(child => TryAddShapes(child, space, shapes));
    }

    private void DrawClipShape(SvgNode node, Matrix3x2F64 matrix)
    {
        var space = node.Transform * matrix;
        DrawClipped(node, node.IsPiece ? "none" : node.Style?.GetText("clip-path") ?? "none", space, () =>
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
        if (!TryOpen(link, "mask", out var element, out var open))
        {
            draw();
            return;
        }

        var style = reader.GetStyle(element);
        var isLuminance = style.GetWord("mask-type", "luminance", "alpha") == "luminance";
        if (isLuminance)
        {
            if (style.GetWord("color-interpolation", "sRGB", "auto", "linearRGB") == "linearRGB" != (frameSpace == BlendSpace.Linear))
            {
                throw new SvgNotSupportedException("a mask by luminance in other numbers than the ones that the frame mixes");
            }
        }
        var isRelative = (string?)element.Attribute("maskUnits") != "userSpaceOnUse";
        var viewport = isRelative ? new SizeF64(1, 1) : node.Viewport;
        double Get(string name, double whole, double share) => SvgReader.GetLength(element, style, name, whole) ?? share * whole;
        var region = RectF64.FromSize(Get("x", viewport.Width, -0.1), Get("y", viewport.Height, -0.1), Get("width", viewport.Width, 1.2), Get("height", viewport.Height, 1.2));
        var regionSpace = GetUnits(isRelative, node) * matrix;
        var space = GetUnits((string?)element.Attribute("maskContentUnits") == "objectBoundingBox", node) * matrix;
        DrawMasked(draw, () => With(open, () => DrawMasked(node, style.GetText("mask"), matrix, () =>
        {
            using var clip = recorder.Clip(region, regionSpace);
            foreach (var child in reader.ReadChildren(element, style, node.Viewport))
            {
                Draw(child, space);
            }
        })), isLuminance);
    }

    /// <summary>Draws something, and keeps it where a mask is.</summary>
    private void DrawMasked(Action draw, Action drawMask, bool isLuminance = false)
    {
        using var group = recorder.Layer(1);
        draw();
        using var mask = recorder.Layer(new LayerOptions { BlendMode = BlendMode.DestinationIn, IsLuminanceMask = isLuminance });
        drawMask();
    }

    /// <summary>
    /// Fills an area with a pattern. Its tile is a picture that repeats as an image. Only if something reaches out of the tile, each one is drawn, and the
    /// area is a clip.
    /// </summary>
    /// <param name="element">The pattern.</param>
    /// <param name="node">The shape that has it.</param>
    /// <param name="area">The inside of the shape, or its line.</param>
    /// <param name="rule">What is inside of the area.</param>
    /// <param name="opacity">The opacity of the paint.</param>
    /// <param name="matrix">The matrix of the shape.</param>
    private void DrawPattern(XElement element, SvgNode node, GeometryPath area, FillRule rule, double opacity, in Matrix3x2F64 matrix)
    {
        var chain = reader.GetChain(element, "pattern");
        var style = reader.GetStyle(element);
        var isRelative = IsRelative(chain, "patternUnits", true);
        var viewport = isRelative ? new SizeF64(1, 1) : node.Viewport;
        double Get(string name, double whole) => GetFirst<double?>(chain, name, text => SvgText.TryParseLength(text, style.FontSize, whole, out var value) ? value : null) ?? 0;
        var tile = GetUnits(isRelative, node).TransformBounds(RectF64.FromSize(Get("x", viewport.Width), Get("y", viewport.Height), Get("width", viewport.Width), Get("height", viewport.Height)));
        var own = GetFirst<Matrix3x2F64?>(chain, "patternTransform", text => SvgText.TryParseTransform(text, style, out var value) ? value : null) ?? Matrix3x2F64.Identity;
        var transform = SvgReader.GetTransform(style, "", node.Viewport, own);
        var source = chain.FirstOrDefault(item => item.Elements().Any(child => child.Name.Namespace == SvgReader.Namespace));
        if (tile.IsEmpty || source is null || _open.Contains(element) || !transform.TryInvert(out var inverse))
        {
            return;
        }

        var viewBox = chain.Select(SvgReader.GetViewBox).FirstOrDefault(box => box is not null);
        Matrix3x2F64 content;
        if (viewBox is { } box)
        {
            content = SvgReader.FitViewBox(element, box, tile, GetFirst(chain, "preserveAspectRatio", text => text));
        }
        else
        {
            var scale = IsRelative(chain, "patternContentUnits", false) ? node.GetBounds(Matrix3x2F64.Identity)?.Size ?? default : new(1, 1);
            content = Matrix3x2F64.CreateScale(scale.Width, scale.Height) * Matrix3x2F64.CreateTranslation((SizeF64)tile.TopLeft);
        }

        // The image has as many pixels as it covers in the target, so that the target shows its pixels and not a mix with those of its smaller copy.
        var isImage = style.GetWord("overflow", "hidden", "scroll", "visible", "auto") is "hidden" or "scroll";
        var toTarget = transform * matrix * _toPixels;
        var pixels = new Size32(GetPixels(tile.Width, toTarget.M11, toTarget.M12), GetPixels(tile.Height, toTarget.M21, toTarget.M22));
        var tileRecorder = new PictureRecorder();
        var painter = new SvgPainter(reader, tileRecorder, frameSpace)
        {
            _open = _open.Add(element),
            _toPixels = isImage ? Matrix3x2F64.CreateFromRects(tile, new(0, 0, pixels.Width, pixels.Height)) : toTarget,
        };
        using (isImage ? tileRecorder.Clip(tile) : default)
        {
            foreach (var child in reader.ReadChildren(source, reader.GetStyle(source), viewBox?.Size ?? node.Viewport))
            {
                painter.Draw(child, content);
            }
        }
        var picture = tileRecorder.Finish();
        if (isImage)
        {
            using var image = recorder.Layer(opacity);
            recorder.Fill(area, rule, new ImagePattern(new PictureImage(picture, tile, pixels))
            {
                TileX = ImageTile.Repeat,
                TileY = ImageTile.Repeat,
                Transform = Matrix3x2F64.CreateFromRects(new(0, 0, pixels.Width, pixels.Height), tile) * transform,
            }, matrix);
            return;
        }

        var covered = inverse.TransformBounds(area.Bounds);
        var (left, right) = (Math.Floor((covered.Left - tile.Left) / tile.Width), Math.Ceiling((covered.Right - tile.Left) / tile.Width));
        var (top, bottom) = (Math.Floor((covered.Top - tile.Top) / tile.Height), Math.Ceiling((covered.Bottom - tile.Top) / tile.Height));
        if (!((right - left) * (bottom - top) <= 10_000))
        {
            throw new SvgNotSupportedException("a pattern with very many tiles that reach into each other");
        }
        using var shape = recorder.Clip(area, rule, matrix);
        using var layer = recorder.Layer(opacity);
        for (var y = top; y < bottom; y++)
        {
            for (var x = left; x < right; x++)
            {
                recorder.Draw(picture, Matrix3x2F64.CreateTranslation(x * tile.Width, y * tile.Height) * transform * matrix);
            }
        }

        static int GetPixels(double length, double x, double y) => (int)Math.Clamp(Math.Round(length * Math.Sqrt(x * x + y * y)), 1, 8192);
    }

    /// <summary>Gets the element to which a property links, and the open elements inside of it. A link to nothing, or to an element that is open, does nothing.</summary>
    private bool TryOpen(string link, string name, out XElement element, out ImmutableHashSet<XElement> open)
    {
        element = SvgText.TryParseLink(link, out var id, out _) && reader.Find(id) is { } target && target.Name == SvgReader.Namespace + name ? target : null!;
        open = element is null || _open.Contains(element) ? _open : _open.Add(element);
        return open != _open;
    }

    private void With(ImmutableHashSet<XElement> open, Action draw)
    {
        var last = _open;
        _open = open;
        draw();
        _open = last;
    }

    /// <summary>Gets the matrix from the bounds of a node, as the square from 0 to 1, to its space.</summary>
    private static Matrix3x2F64 GetUnits(bool isRelative, SvgNode node)
        => !isRelative ? Matrix3x2F64.Identity : node.GetBounds(Matrix3x2F64.Identity) is { } bounds
            ? Matrix3x2F64.CreateScale(bounds.Width, bounds.Height) * Matrix3x2F64.CreateTranslation((SizeF64)bounds.TopLeft) : Matrix3x2F64.CreateScale(0);

    private static bool IsRelative(List<XElement> chain, string name, bool initial) => GetFirst<bool?>(chain, name, text => text == "objectBoundingBox" ? true : text == "userSpaceOnUse" ? false : null) ?? initial;

    /// <summary>Gets the rule of a shape. The outlines of glyphs always have the one of their font.</summary>
    private static FillRule GetRule(SvgNode node, SvgStyle style, string name) => !node.IsPiece && style.GetWord(name, "nonzero", "evenodd") == "evenodd" ? FillRule.EvenOdd : FillRule.NonZero;

    private static bool IsVisible(SvgStyle style) => style.GetWord("visibility", "visible", "hidden", "collapse") == "visible";
}
