// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Text;
using XenoAtom.Drawing.Helpers;
using XenoAtom.Drawing.Text;

namespace XenoAtom.Drawing.Svg;

/// <summary>Reads the elements of a file, and what they say, into nodes for the <see cref="SvgPainter"/>.</summary>
internal sealed partial class SvgReader : IDisposable
{
    /// <summary>The size of a picture that does not say one, as in a browser.</summary>
    private static readonly SizeF64 s_defaultSize = new(300, 150);

    private static readonly HashSet<string> s_shapes = ["rect", "circle", "ellipse", "line", "polyline", "polygon", "path"];
    private static readonly HashSet<string> s_graphics = [.. s_shapes, "a", "g", "image", "svg", "switch", "text", "use"];

    /// <summary>Elements that show nothing where they stand. A picture without others of them is complete.</summary>
    private static readonly HashSet<string> s_silent =
        ["clipPath", "defs", "desc", "filter", "linearGradient", "marker", "mask", "metadata", "pattern", "radialGradient", "stop", "style", "symbol", "title", "view"];

    private readonly SvgContext _context;
    private readonly SvgElement _root;
    private readonly SvgStyleSheet _sheet;
    private readonly Dictionary<string, SvgElement> _ids = [];
    private readonly Dictionary<SvgElement, SvgStyle> _styles = [];

    /// <summary>The elements that are being read, to find those that contain themselves.</summary>
    private readonly HashSet<SvgElement> _open = [];

    /// <param name="text">The file.</param>
    /// <param name="context">What all files in each other share.</param>
    /// <exception cref="InvalidDataException">The file is damaged, or no SVG.</exception>
    public SvgReader(string text, SvgContext context)
    {
        _context = context;
        _root = new SvgXmlReader(text, context).Read();
        if (_root is not { IsSvg: true, Name: "svg" })
        {
            throw new InvalidDataException($"The file is no SVG: its root element is '{(_root.Name.Length > 40 ? _root.Name[..40] : _root.Name)}'.");
        }
        _sheet = new(_root, context);
        AddIds(_root);
        (Size, ViewBox) = (GetSize(), GetViewBox(_root));
    }

    public SvgContext Context => _context;

    /// <summary>Gets the images of the patterns that were drawn.</summary>
    public Dictionary<SvgPainter.TileKey, PictureImage> Tiles { get; } = [];

    /// <summary>Gets the size of the picture.</summary>
    public SizeF64 Size { get; }

    /// <summary>Gets the attribute <c>viewBox</c> of the root.</summary>
    public RectF64? ViewBox { get; }

    public void Dispose() => _textBuilder?.Dispose();

    /// <summary>Draws the whole file.</summary>
    /// <exception cref="InvalidDataException">The file is over a limit.</exception>
    public Picture Draw()
    {
        var recorder = new PictureRecorder();
        using (recorder.Clip(new RectF64(PointF64.Zero, Size)))
        {
            var style = GetStyle(_root);
            if (Passes(_root) && !IsHidden(style))
            {
                if (style.Get("background-color", Colors.Transparent, SvgText.TryParseColor) is { A: > 0 } background) // Only a style can set it
                {
                    recorder.FillRect(new RectF64(PointF64.Zero, Size), background);
                }
                _open.Add(_root);
                var content = CreateViewport(_root, style, new(PointF64.Zero, Size), isClipped: false);
                var node = new SvgNode { Style = style, Transform = GetTransform(style, Size, initialOrigin: Size / 2), Viewport = Size, Children = [content] };
                new SvgPainter(this, recorder, Matrix3x2F64.CreateScale(_context.Options.PatternScale)).Draw(node, Matrix3x2F64.Identity);
            }
        }
        return recorder.Finish();
    }

    private void AddIds(SvgElement element)
    {
        if (element["id"] is { } id)
        {
            _ids.TryAdd(id, element);
        }
        foreach (var node in element.Nodes)
        {
            if (node is SvgElement child)
            {
                AddIds(child); // Not deeper than the reader of XML allows
            }
        }
    }

    private SizeF64 GetSize()
    {
        var style = GetStyle(_root);
        var viewBox = GetViewBox(_root) is { IsEmpty: false } box ? box.Size : (SizeF64?)null;
        var whole = viewBox ?? s_defaultSize;
        double? Get(string name, double whole) => GetLength(_root, style, name, whole) is > 0 and var value ? value : null;
        var (width, height) = (Get("width", whole.Width), Get("height", whole.Height));
        if (viewBox is not null && width is null != height is null)
        {
            // The other one follows from the proportions
            var size = new SizeF64(width ?? height!.Value * whole.Width / whole.Height, height ?? width!.Value * whole.Height / whole.Width);
            return size is { Width: > 0 and < double.PositiveInfinity, Height: > 0 and < double.PositiveInfinity } ? size : whole;
        }
        return new(width ?? whole.Width, height ?? whole.Height);
    }

    /// <summary>Gets the style of an element at its place in the file.</summary>
    public SvgStyle GetStyle(SvgElement element)
    {
        if (!_styles.TryGetValue(element, out var style))
        {
            style = CreateStyle(element, element.Parent is null ? null : GetStyle(element.Parent));
            _styles.Add(element, style);
        }
        return style;
    }

    /// <summary>Gets the element with a name that a link has. The letters of the name can be written as in an address, with <c>%</c>.</summary>
    public SvgElement? Find(string id) => _ids.GetValueOrDefault(id) ?? (id.Contains('%') ? _ids.GetValueOrDefault(Uri.UnescapeDataString(id)) : null);

    /// <summary>Gets the element to which another one refers.</summary>
    public SvgElement? GetTarget(SvgElement element)
    {
        var link = element.Link;
        if (link is ['#', ..])
        {
            return Find(link[1..]);
        }
        if (link != "")
        {
            _context.Omit("a link to an element of another file", element.Line);
        }
        return null;
    }

    /// <summary>Gets the elements in which an attribute of a gradient or of a pattern can be: the element, the one to which it refers, and so on.</summary>
    public List<SvgElement> GetChain(SvgElement element, params ReadOnlySpan<string> names)
    {
        var chain = new List<SvgElement>();
        for (var next = element; next is { IsSvg: true } && names.Contains(next.Name) && !chain.Contains(next); next = GetTarget(next))
        {
            chain.Add(next);
            _context.Spend(chain.Count + next.Attributes.Length);
        }
        return chain;
    }

    /// <summary>Gets the matrix of an element, with its <c>transform-origin</c>. The one of the root is its center if it has none, as for a box of CSS.</summary>
    /// <param name="style">The style of the element.</param>
    /// <param name="box">What 100 % is.</param>
    /// <param name="own">The matrix, if it is not the property <c>transform</c>.</param>
    /// <param name="initialOrigin">The origin if the element says none.</param>
    public static Matrix3x2F64 GetTransform(SvgStyle style, SizeF64 box, Matrix3x2F64? own = null, SizeF64 initialOrigin = default)
    {
        var matrix = own ?? style.GetTransform(box);
        if (matrix.IsIdentity)
        {
            return matrix;
        }
        var origin = style.Get("transform-origin", initialOrigin, (string text, SvgStyle style, out SizeF64 origin) =>
        {
            var words = SvgText.Split(text);
            words = words.Length == 3 && SvgText.TryParseLength(words[2], style, double.NaN, out _) ? words[..2] : words; // How far in front of the picture changes nothing
            return SvgText.TryParsePosition(words, style, box, canHaveSides: false, out origin);
        });
        return Matrix3x2F64.CreateTranslation(-origin) * matrix * Matrix3x2F64.CreateTranslation(origin);
    }

    /// <summary>Reads the elements in another one.</summary>
    public List<SvgNode> ReadChildren(SvgElement parent, SvgStyle style, SizeF64 viewport)
    {
        var nodes = new List<SvgNode>();
        var isSwitch = parent.Name == "switch";
        foreach (var element in parent.Elements)
        {
            if (!s_graphics.Contains(element.Name))
            {
                OmitUnknown(element);
                continue;
            }
            if (Read(element, style, viewport) is { } node)
            {
                nodes.Add(node);
            }
            if (isSwitch && Passes(element))
            {
                break;
            }
        }
        return nodes;
    }

    private void OmitUnknown(SvgElement element)
    {
        if (!s_silent.Contains(element.Name) && !s_graphics.Contains(element.Name))
        {
            _context.Omit($"the element '{element.Name}'", element.Line);
        }
    }

    private SvgNode? Read(SvgElement element, SvgStyle parentStyle, SizeF64 viewport)
    {
        _context.Spend(SvgContext.StepsOfElement + 8 * element.Attributes.Length);
        if (!s_graphics.Contains(element.Name) || !Passes(element))
        {
            return null; // Definitions, descriptions, and what SVG does not know
        }
        var style = CreateStyle(element, parentStyle);
        if (IsHidden(style) || !_open.Add(element))
        {
            return null;
        }

        if (element.Nodes.Count > 0 && element.Name is not ("g" or "a" or "switch" or "svg" or "text"))
        {
            _context.Spend(16 * element.Nodes.Count);
            foreach (var child in element.Elements)
            {
                OmitUnknown(child); // Such as an animation
            }
        }

        using var level = _context.Enter();
        SvgShape? shape = null;
        SvgImage? image = null;
        RectF64 imageRect = default;
        var imageTransform = Matrix3x2F64.Identity;
        IReadOnlyList<SvgNode> children = [];
        RectF64? textBounds = null;
        var place = Matrix3x2F64.Identity;
        switch (element.Name)
        {
            case "g" or "a" or "switch":
                children = ReadChildren(element, style, viewport);
                break;
            case "svg":
                children = [CreateViewport(element, style, GetRect(element, style, viewport))];
                break;
            case "use":
                // Its place is a part of its own space, in which its clip, its mask and its filter are too
                place = GetPlace(element, style, viewport);
                children = GetTarget(element) is { } target && ReadUse(element, target, style, viewport) is { } used ? [used] : [];
                break;
            case "image":
                image = ReadImage(element, style, viewport, out imageRect, out imageTransform);
                break;
            case "text":
                children = ReadText(element, style, viewport, out textBounds);
                break;
            default:
                shape = ReadShape(element, style, viewport);
                break;
        }
        _open.Remove(element);
        var node = new SvgNode
        {
            Style = style,
            Viewport = viewport,
            Path = shape?.Path,
            Shape = shape,
            PathLength = element["pathLength"] is { } text && SvgText.TryParseNumber(text, out var pathLength) ? pathLength : null,
            Image = image,
            ImageRect = imageRect,
            ImageTransform = imageTransform,
            Children = children,
            TextBounds = textBounds,
        };
        node.Transform = place * GetTransform(node, style, place);
        return node;
    }

    // With `transform-box`, 100 % is the size of the element, and its corner is the origin
    private Matrix3x2F64 GetTransform(SvgNode node, SvgStyle style, in Matrix3x2F64 place)
    {
        var box = style.Has("transform-box") ? style.GetWord("transform-box", "view-box", "fill-box", "content-box", "stroke-box", "border-box") : "view-box";
        if (box == "view-box" || !style.Has("transform"))
        {
            return GetTransform(style, node.Viewport);
        }
        var bounds = place.TransformBounds(box is "stroke-box" or "border-box" ? GetStrokeBox(node) : node.GetBounds(_context) ?? default);
        var corner = (SizeF64)bounds.TopLeft;
        return Matrix3x2F64.CreateTranslation(-corner) * GetTransform(style, bounds.Size) * Matrix3x2F64.CreateTranslation(corner);
    }

    /// <summary>Gets the bounds of a node with its lines, in its own space. It is exact for simple shapes, and too large for the others.</summary>
    public RectF64 GetStrokeBox(SvgNode node)
    {
        var bounds = node.GetBounds(_context);
        Add(node, Matrix3x2F64.Identity);
        return bounds ?? default;

        void Add(SvgNode node, Matrix3x2F64 matrix)
        {
            using var level = _context.Enter();
            _context.Spend(32);
            if (node is { Path: { IsEmpty: false } path, Style: { } style } && style.GetText("stroke") != "none" && SvgPainter.GetStrokeWidth(node, style) / 2 is > 0 and var half)
            {
                var side = new SizeF64(half, half);
                var isStraight = matrix is { M12: 0, M21: 0 };
                var own = new RectF64(path.Bounds.TopLeft - side, path.Bounds.BottomRight + side);
                var cap = style.GetWord("stroke-linecap", "butt", "round", "square");
                if (path.TryGetLine(out var start, out var end) && start != end && cap != "round")
                {
                    var way = (end - start) * (half / Math.Sqrt((end - start).Width * (end - start).Width + (end - start).Height * (end - start).Height));
                    var (across, along) = (new SizeF64(-way.Height, way.Width), cap == "square" ? way : default);
                    own = new PathBuilder().AddPolygon(start - along + across, start - along - across, end + along - across, end + along + across).Build().Transform(matrix).Bounds;
                }
                else
                {
                    if (path.Shape != PathShape.Rectangle && !(isStraight && path.Shape is PathShape.Ellipse or PathShape.RoundedRectangle))
                    {
                        style.Omit("'stroke-box' of a path");
                    }
                    own = matrix.TransformBounds(own);
                }
                bounds = bounds is { } all ? new(PointF64.Min(all.TopLeft, own.TopLeft), PointF64.Max(all.BottomRight, own.BottomRight)) : own;
            }
            foreach (var child in node.Children)
            {
                Add(child, child.Transform * matrix);
            }
        }
    }

    /// <summary>Reads the shapes of a clip. A <c>use</c> can bring one, but no group.</summary>
    public List<SvgNode> ReadClip(SvgElement clip, SizeF64 viewport)
    {
        var style = GetStyle(clip);
        var nodes = new List<SvgNode>();
        foreach (var element in clip.Elements)
        {
            if (IsShape(element) && Read(element, style, viewport) is { } node)
            {
                nodes.Add(node);
            }
        }
        return nodes;

        bool IsShape(SvgElement element)
            => s_shapes.Contains(element.Name) || element.Name == "text" || (element.Name == "use" && GetTarget(element) is { IsSvg: true, Name: not "use" } target && IsShape(target));
    }

    /// <summary>Reads what a step <c>feImage</c> draws: an element as <c>use</c> does it, or an image that fills a rectangle.</summary>
    public SvgNode? ReadStepImage(SvgElement step, SizeF64 viewport, RectF64 rect)
    {
        var style = GetStyle(step);
        if (step.Link is "" or ['#', ..])
        {
            return GetTarget(step) is { } target && ReadUse(step, target, style, viewport) is { } content ? new() { Transform = GetPlace(step, style, viewport), Viewport = viewport, Children = [content] } : null;
        }
        return GetImage(step) is not { } image || rect.IsEmpty ? null : new() { Style = style, Viewport = viewport, Image = image, ImageRect = rect, ImageTransform = FitViewBox(step, image.Bounds, rect) };
    }

    /// <summary>Reads the content of a marker once for all points of a path.</summary>
    /// <param name="marker">The element.</param>
    /// <param name="around">What 100 % is where the path stands.</param>
    /// <returns>A node whose space has its origin at the point of the path.</returns>
    public SvgNode? ReadMarker(SvgElement marker, SizeF64 around)
    {
        _context.Spend(SvgContext.StepsOfElement);
        var style = GetStyle(marker);
        var size = new SizeF64(GetLength(marker, style, "markerWidth", around.Width) ?? 3, GetLength(marker, style, "markerHeight", around.Height) ?? 3);
        var viewBox = GetViewBox(marker);
        if (size.IsEmpty || viewBox is { IsEmpty: true })
        {
            return null; // With `display: none`, it can still be used
        }
        var rect = new RectF64(PointF64.Zero, size);
        var viewport = viewBox?.Size ?? size;
        var fit = viewBox is { } box ? FitViewBox(marker, box, rect) : Matrix3x2F64.Identity;
        var reference = fit.Transform(new PointF64(GetReference("refX", viewport.Width), GetReference("refY", viewport.Height)));
        return new()
        {
            Transform = Matrix3x2F64.CreateTranslation(-reference.X, -reference.Y),
            Viewport = viewport,
            Children = [new() { Style = style, View = ClipsContent(style) ? rect : null, Transform = fit, Viewport = viewport, Children = ReadChildren(marker, style, viewport) }],
        };

        double GetReference(string name, double whole) => marker[name] switch
        {
            "left" or "top" => 0,
            "center" => whole / 2,
            "right" or "bottom" => whole,
            _ => GetLength(marker, style, name, viewBox is null ? name == "refX" ? around.Width : around.Height : whole) ?? 0,
        };
    }

    /// <summary>Gets the image to which an element links.</summary>
    private SvgImage? GetImage(SvgElement element)
    {
        if (element.Link is var link && link is "" or ['#', ..])
        {
            return null;
        }
        element.Image ??= (link.StartsWith("data:", StringComparison.OrdinalIgnoreCase) ? DecodeImage(link, element.Line) : LoadImage(link, element.Line)) ?? SvgImage.Missing;
        return element.Image == SvgImage.Missing ? null : element.Image;
    }

    private SvgImage? LoadImage(string link, int line)
    {
        if (_context.Options.LoadImage?.Invoke(link) is not { } image)
        {
            _context.Omit($"the image '{link}', which is not in the file", line);
            return null;
        }
        return new(image, null, new(image.Size.Width, image.Size.Height), 0);
    }

    private SvgImage? DecodeImage(string link, int line)
    {
        var comma = link.IndexOf(',');
        if (comma < 0 || !TryDecodeData(link.AsSpan(comma + 1), link.AsSpan(0, comma).TrimEnd().EndsWith(";base64", StringComparison.OrdinalIgnoreCase), out var data))
        {
            _context.Omit("an image with damaged data", line);
            return null;
        }
        if (link.StartsWith("data:image/svg", StringComparison.OrdinalIgnoreCase))
        {
            return ReadInnerFile(data, line);
        }

        var limit = Math.Max(1, _context.ImageBytes);
        var options = new BitmapDecodeOptions { MaxBytes = limit, AllowIncomplete = true, IgnoreUnsupportedProfile = true };
        if (!Bitmap.TryDecode(data, options, out var bitmap, out var error))
        {
            _context.Omit(error switch
            {
                BitmapDecodeError.LimitExceeded => "an image that is too large",
                BitmapDecodeError.Damaged => "an image with damaged data",
                _ => "an image of a format that is not supported",
            }, line);
            return null;
        }
        _context.SpendImageBytes(bitmap.Pixels.Length);
        return new(bitmap, null, new(bitmap.Width, bitmap.Height), 0);
    }

    // It shares all limits with this file, and sees none of its elements.
    private SvgImage? ReadInnerFile(byte[] data, int line)
    {
        using var level = _context.Enter();
        var (color, lineOfImage) = (_context.CurrentColor, _context.LineOfImage);
        (_context.CurrentColor, _context.LineOfImage) = (Colors.Black, lineOfImage ?? line);
        try
        {
            var text = SvgPicture.Decode(data);
            _context.Spend(text.Length);
            using var reader = new SvgReader(text, _context);
            var start = _context.SpentSteps;
            return new(null, reader.Draw(), reader.Size, _context.SpentSteps - start);
        }
        catch (InvalidDataException) when (!_context.IsExhausted)
        {
            _context.Omit("an image with damaged data", line);
            return null;
        }
        finally
        {
            (_context.CurrentColor, _context.LineOfImage) = (color, lineOfImage);
        }
    }

    private static bool TryDecodeData(ReadOnlySpan<char> text, bool isBase64, out byte[] data)
    {
        if (isBase64)
        {
            // Some programs write %3D for the padding, or leave it out
            var letters = text.Contains('%') ? Uri.UnescapeDataString(text.ToString()) : text.ToString();
            letters = letters.TrimEnd([.. SvgText.Spaces, '=']);
            var count = letters.Length;
            foreach (var letter in letters)
            {
                count -= letter is ' ' or '\t' or '\r' or '\n' ? 1 : 0;
            }
            letters += (count % 4) switch { 2 => "==", 3 => "=", _ => "" };
            data = new byte[letters.Length / 4 * 3 + 3];
            var isValid = Convert.TryFromBase64String(letters, data, out var length);
            Array.Resize(ref data, isValid ? length : 0);
            return isValid;
        }
        data = Encoding.UTF8.GetBytes(Uri.UnescapeDataString(text.ToString()));
        return true;
    }

    /// <summary>Reads an element <c>image</c> with its place.</summary>
    private SvgImage? ReadImage(SvgElement element, SvgStyle style, SizeF64 viewport, out RectF64 rect, out Matrix3x2F64 transform)
    {
        (rect, transform) = (default, Matrix3x2F64.Identity);
        if (GetImage(element) is not { } image)
        {
            return null;
        }

        // One length that is missing follows from the other one
        var (width, height) = (GetLength(element, style, "width", viewport.Width), GetLength(element, style, "height", viewport.Height));
        var size = new SizeF64(width ?? (height ?? image.Size.Height) * image.Size.Width / image.Size.Height, height ?? (width ?? image.Size.Width) * image.Size.Height / image.Size.Width);
        rect = RectF64.FromSize(GetLength(element, style, "x", viewport.Width) ?? 0, GetLength(element, style, "y", viewport.Height) ?? 0, size.Width, size.Height);
        if (rect.IsEmpty)
        {
            return null;
        }
        transform = FitViewBox(element, image.Bounds, rect);
        return image;
    }

    private static Matrix3x2F64 GetPlace(SvgElement element, SvgStyle style, SizeF64 viewport)
        => Matrix3x2F64.CreateTranslation(GetLength(element, style, "x", viewport.Width) ?? 0, GetLength(element, style, "y", viewport.Height) ?? 0);

    /// <summary>Reads the element that a <c>use</c> shows, without the place of the <c>use</c>.</summary>
    private SvgNode? ReadUse(SvgElement use, SvgElement target, SvgStyle style, SizeF64 viewport)
    {
        if (target is { IsSvg: true, Name: "symbol" or "svg" })
        {
            // The size of the `use` replaces the one of the element
            var targetStyle = CreateStyle(target, style);
            if (IsHidden(targetStyle) || !_open.Add(target))
            {
                return null;
            }
            using var level = _context.Enter();
            var own = GetRect(target, targetStyle, viewport);
            var rect = new RectF64(own.TopLeft, new SizeF64(GetLength(use, style, "width", viewport.Width) ?? own.Width, GetLength(use, style, "height", viewport.Height) ?? own.Height));
            var content = CreateViewport(target, targetStyle, rect);
            _open.Remove(target);
            return new() { Style = targetStyle, Transform = GetTransform(targetStyle, viewport), Viewport = viewport, Children = [content] };
        }
        return target.IsSvg ? Read(target, style, viewport) : null;
    }

    /// <summary>Reads what is in an element with a view of its own.</summary>
    private SvgNode CreateViewport(SvgElement element, SvgStyle style, RectF64 rect, bool isClipped = true)
    {
        _context.Spend(SvgContext.StepsOfElement);
        var viewBox = GetViewBox(element);
        if (rect.IsEmpty || viewBox is { IsEmpty: true })
        {
            return new();
        }
        var size = viewBox?.Size ?? rect.Size;
        return new()
        {
            Transform = viewBox is { } box ? FitViewBox(element, box, rect) : Matrix3x2F64.CreateTranslation((SizeF64)rect.TopLeft),
            View = isClipped && ClipsContent(style) ? rect : null,
            Viewport = size,
            Children = ReadChildren(element, style, size),
        };
    }

    /// <summary>Gets whether an element with a view of its own hides what is outside.</summary>
    public static bool ClipsContent(SvgStyle style) => !style.Has("overflow") || style.GetWord("overflow", "visible", "hidden", "scroll", "auto") is "hidden" or "scroll";

    /// <summary>Gets the matrix from a <c>viewBox</c> to the rectangle that shows it.</summary>
    public static Matrix3x2F64 FitViewBox(SvgElement element, RectF64 box, RectF64 rect, string? alignment = null)
    {
        var words = SvgText.Split(alignment ?? element["preserveAspectRatio"] ?? "");
        var (x, y) = (rect.Width / box.Width, rect.Height / box.Height);
        var align = words.Length == 0 ? "xMidYMid" : words[0];
        if (align != "none")
        {
            x = y = words is [_, "slice"] ? Math.Max(x, y) : Math.Min(x, y);
        }
        var (left, top) = (rect.Width - box.Width * x, rect.Height - box.Height * y);
        return Matrix3x2F64.CreateTranslation(-box.Left, -box.Top) * Matrix3x2F64.CreateScale(x, y) * Matrix3x2F64.CreateTranslation(
            rect.Left + left * (align.StartsWith("xMin", StringComparison.Ordinal) ? 0 : align.StartsWith("xMax", StringComparison.Ordinal) ? 1 : 0.5),
            rect.Top + top * (align.EndsWith("YMin", StringComparison.Ordinal) ? 0 : align.EndsWith("YMax", StringComparison.Ordinal) ? 1 : 0.5));
    }

    public static RectF64? GetViewBox(SvgElement element)
        => element["viewBox"] is { } text && SvgText.ParseNumbers(text, out var isWhole) is [var x, var y, >= 0 and var width, >= 0 and var height] && isWhole
           && RectF64.FromSize(x, y, width, height) is var box && IsFinite(box) ? box : null;

    /// <summary>Gets whether a rectangle has a size too. Two finite sides can be too far from each other for that.</summary>
    public static bool IsFinite(RectF64 rect) => rect.IsFinite && double.IsFinite(rect.Width) && double.IsFinite(rect.Height);

    private SvgShape? ReadShape(SvgElement element, SvgStyle style, SizeF64 viewport)
    {
        if (element.Name is "path" or "polyline" or "polygon")
        {
            if (style.Has("d") && style.GetPath() is { } own)
            {
                _context.Spend(2 * own.Length);
                return ReadPath(own); // Its variables can be others in each `use`
            }
            element.Shape ??= element.Name == "path" ? ReadPath(element.Find("d")) : ReadPolygon(element);
            return element.Shape;
        }

        var builder = new PathBuilder();
        var (width, height, diagonal) = (viewport.Width, viewport.Height, GetDiagonal(viewport));
        double Get(string name, double whole) => GetLength(element, style, name, whole) ?? 0;
        double? GetPositive(string name, double whole) => GetLength(element, style, name, whole) is >= 0 and var value ? value : null; // A negative one is an error
        switch (element.Name)
        {
            case "rect":
                var rect = RectF64.FromSize(Get("x", width), Get("y", height), Get("width", width), Get("height", height));
                var (radiusX, radiusY) = (GetPositive("rx", width), GetPositive("ry", height));
                var radius = new SizeF64(Math.Min(radiusX ?? radiusY ?? 0, rect.Width / 2), Math.Min(radiusY ?? radiusX ?? 0, rect.Height / 2));
                if (rect.IsEmpty)
                {
                    return null;
                }
                _ = radius.IsEmpty ? builder.AddRect(rect) : builder.AddRoundedRect(new(rect, radius));
                break;
            case "line":
                builder.MoveTo(new(Get("x1", width), Get("y1", height))).LineTo(new(Get("x2", width), Get("y2", height)));
                break;
            default:
                var (x, y) = element.Name == "circle" ? (GetPositive("r", diagonal), null) : (GetPositive("rx", width), GetPositive("ry", height));
                var center = new PointF64(Get("cx", width), Get("cy", height));
                var half = new SizeF64(x ?? y ?? 0, y ?? x ?? 0);
                if (half.IsEmpty)
                {
                    return null;
                }
                builder.AddEllipse(new(center - half, center + half));
                break;
        }
        var path = builder.Build();
        var innerVerbs = new List<int>();
        for (var i = 0; i < path.Verbs.Length; i++)
        {
            if (path.Verbs[i] == PathVerb.Cubic)
            {
                innerVerbs.Add(i++); // The builder makes two curves of each round corner
            }
        }
        return new(path, innerVerbs);
    }

    private static SvgShape ReadPath(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return SvgShape.Empty;
        }
        var (builder, innerVerbs) = (new PathBuilder(), new List<int>());
        new SvgPathReader(text, builder) { InnerVerbs = innerVerbs }.TryRead(); // What is before an error is drawn
        return new(builder.Build(), innerVerbs);
    }

    private static SvgShape ReadPolygon(SvgElement element)
    {
        var numbers = SvgText.ParseNumbers(element.Find("points"), out _);
        if (numbers.Length < 4)
        {
            return SvgShape.Empty;
        }
        var builder = new PathBuilder().MoveTo(new(numbers[0], numbers[1]));
        for (var i = 2; i + 1 < numbers.Length; i += 2)
        {
            builder.LineTo(new(numbers[i], numbers[i + 1]));
        }
        return new((element.Name == "polygon" ? builder.Close() : builder).Build(), []);
    }

    /// <summary>Gets what 100 % is for a length that is neither horizontal nor vertical.</summary>
    public static double GetDiagonal(SizeF64 viewport) => Math.Sqrt((viewport.Width * viewport.Width + viewport.Height * viewport.Height) / 2);

    private static RectF64 GetRect(SvgElement element, SvgStyle style, SizeF64 viewport)
        => RectF64.FromSize(GetLength(element, style, "x", viewport.Width) ?? 0, GetLength(element, style, "y", viewport.Height) ?? 0,
            GetLength(element, style, "width", viewport.Width) ?? viewport.Width, GetLength(element, style, "height", viewport.Height) ?? viewport.Height);

    /// <summary>Gets an attribute with a length, or <c>null</c> if it is missing or wrong. For the size of a shape, a style can say it too.</summary>
    public static double? GetLength(SvgElement element, SvgStyle style, string name, double whole)
    {
        var text = element[name];
        if (SvgStyle.IsSize(element, name))
        {
            if (style.Has(name))
            {
                var canBeNegative = name is "x" or "y" or "cx" or "cy";
                return style.Get(name, null, (string text, SvgStyle style, out double? length) =>
                {
                    var isLength = SvgText.TryParseLength(text, style, whole, out var number);
                    length = isLength ? number : null;
                    return isLength ? canBeNegative || number >= 0 : text is "auto" or "min-content" or "max-content" or "fit-content" && !canBeNegative;
                });
            }
            text = text is null ? null : style.ReplaceVariables(text);
        }
        return text is not null && SvgText.TryParseLength(text, style, whole, out var value) ? value : null;
    }

    private SvgStyle CreateStyle(SvgElement element, SvgStyle? parent) => new(_context, element, parent, _sheet.GetValues(element));

    private static bool IsHidden(SvgStyle style) => style.GetWord("display", "inline", "none") == "none";

    /// <summary>Gets whether an element is for a program without extensions, whose user reads British and American English.</summary>
    private static bool Passes(SvgElement element)
        => element["requiredExtensions"] is null
           && (element["systemLanguage"] is not { } languages || Array.Exists(languages.Split(','), static language => (language.Trim() + "-").StartsWith("en-", StringComparison.OrdinalIgnoreCase)));
}
