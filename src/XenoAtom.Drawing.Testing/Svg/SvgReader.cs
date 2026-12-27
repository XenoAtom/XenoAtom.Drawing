using System.Xml;
using System.Xml.Linq;

namespace XenoAtom.Drawing.Testing.Svg;

/// <summary>
/// Reads the part of SVG that the tests need. What it does not understand gives a <see cref="SvgNotSupportedException"/>, and never a wrong picture. It reads
/// no other file and no address, and refuses a DTD.
/// </summary>
internal sealed partial class SvgReader
{
    public static readonly XNamespace Namespace = "http://www.w3.org/2000/svg";
    private static readonly XNamespace s_link = "http://www.w3.org/1999/xlink";
    private static readonly HashSet<string> s_shapes = ["rect", "circle", "ellipse", "line", "polyline", "polygon", "path"];
    private static readonly HashSet<string> s_graphics = [.. s_shapes, "a", "foreignObject", "g", "image", "svg", "switch", "text", "use"];

    private readonly XElement _root;
    private readonly SvgStyleSheet _sheet;
    private readonly Dictionary<string, XElement> _ids = [];
    private readonly Dictionary<XElement, SvgStyle> _styles = [];

    /// <summary>The elements that are being read, to find those that contain themselves.</summary>
    private readonly HashSet<XElement> _open = [];

    public SvgReader(byte[] file)
    {
        using var reader = XmlReader.Create(new MemoryStream(file), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        _root = XElement.Load(reader);
        _sheet = new(_root);
        foreach (var element in _root.DescendantsAndSelf())
        {
            if ((string?)element.Attribute("id") is { } id)
            {
                _ids.TryAdd(id, element);
            }
        }
    }

    /// <summary>Reads the picture for a number of pixels.</summary>
    public SvgNode Read(Size32 pixels)
    {
        var style = GetStyle(_root);
        var viewBox = GetViewBox(_root);
        double? Get(string name, double? whole) => (string?)_root.Attribute(name) is not { } text ? null
            : text.Contains('%') && whole is null ? throw new SvgNotSupportedException("a root whose size is a share of nothing")
            : SvgText.TryParseLength(text, style.FontSize, whole ?? 0, out var value) ? value : null;
        var (width, height) = (Get("width", viewBox?.Width) ?? viewBox?.Width, Get("height", viewBox?.Height) ?? viewBox?.Height);
        if (width is not > 0 || height is not > 0)
        {
            throw new SvgNotSupportedException("a root without a size");
        }

        var size = new SizeF64(width.Value, height.Value);
        _open.Add(_root);
        var content = CreateViewport(_root, style, new(default, size), size, isClipped: false);
        return new()
        {
            Transform = Matrix3x2F64.CreateScale(pixels.Width / size.Width, pixels.Height / size.Height),
            Children = Passes(_root) && !IsHidden(style) ? [GetBackground(style, size), new() { Style = style, Transform = GetTransform(style, "transform", size, initialOrigin: size / 2), Viewport = size, Children = [content] }] : [],
        };
    }

    /// <summary>Gets the color behind the whole picture, which only a style can set.</summary>
    private static SvgNode GetBackground(SvgStyle style, SizeF64 size)
        => new() { Style = new(null, new Dictionary<string, string> { ["fill"] = style.GetText("background-color") }), Viewport = size, Path = new PathBuilder().AddRect(new(default, size)).Build() };

    /// <summary>Gets the style of an element at its place in the file.</summary>
    public SvgStyle GetStyle(XElement element)
        => _styles.TryGetValue(element, out var style) ? style : _styles[element] = CreateStyle(element, element.Parent is null ? null : GetStyle(element.Parent));

    /// <summary>Gets the element with a name that a link has.</summary>
    public XElement? Find(string id) => _ids.GetValueOrDefault(id);

    /// <summary>Gets the element to which another one refers. The attribute without a namespace is the newer one, and counts first.</summary>
    public XElement? GetTarget(XElement element)
    {
        var link = GetLink(element);
        return link is null ? null : link.StartsWith('#') ? Find(link[1..]) : element.Name.LocalName == "use" ? throw new SvgNotSupportedException("a link to another file") : null;
    }

    /// <summary>Gets the elements in which an attribute of a gradient or of a pattern can be: the element, the one to which it refers, and so on.</summary>
    public List<XElement> GetChain(XElement element, params ReadOnlySpan<string> names)
    {
        var chain = new List<XElement>();
        for (var next = element; next is not null && names.Contains(next.Name.LocalName) && !chain.Contains(next); next = GetTarget(next))
        {
            chain.Add(next);
        }
        return chain;
    }

    /// <summary>Gets the matrix of an element, with its <c>transform-origin</c>. The one of the root is its center if it has none, as for a box of CSS.</summary>
    public static Matrix3x2F64 GetTransform(SvgStyle style, string name, SizeF64 viewport, Matrix3x2F64? own = null, SizeF64 initialOrigin = default)
    {
        var matrix = own ?? style.Get(name, Matrix3x2F64.Identity, SvgText.TryParseTransform);
        var origin = style.Get("transform-origin", initialOrigin, (string text, SvgStyle style, out SizeF64 origin) =>
        {
            var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0)
            {
                origin = default;
                return false;
            }
            var isTurned = words is ["top" or "bottom", ..] or [_, "left" or "right"];
            var (isX, x) = Get(isTurned ? words.Length > 1 ? words[1] : "center" : words[0], viewport.Width);
            var (isY, y) = Get(isTurned ? words[0] : words.Length > 1 ? words[1] : "center", viewport.Height);
            origin = new(x, y);
            return isX && isY && words.Length <= 2;

            (bool, double) Get(string word, double whole) => word switch
            {
                "left" or "top" => (true, 0),
                "center" => (true, whole / 2),
                "right" or "bottom" => (true, whole),
                _ => (SvgText.TryParseLength(word, style.FontSize, whole, out var value), value),
            };
        });
        return Matrix3x2F64.CreateTranslation(-origin) * matrix * Matrix3x2F64.CreateTranslation(origin);
    }

    /// <summary>Reads the elements in another one.</summary>
    public List<SvgNode> ReadChildren(XElement parent, SvgStyle style, SizeF64 viewport)
    {
        var elements = parent.Elements().Where(element => element.Name.Namespace == Namespace);
        if (parent.Name.LocalName == "switch")
        {
            elements = elements.Where(element => s_graphics.Contains(element.Name.LocalName) && Passes(element)).Take(1);
        }
        return [.. elements.Select(element => Read(element, style, viewport)).OfType<SvgNode>()];
    }

    private SvgNode? Read(XElement element, SvgStyle parentStyle, SizeF64 viewport)
    {
        var name = element.Name.LocalName;
        if (!s_graphics.Contains(name) || !Passes(element))
        {
            return null; // Definitions, descriptions, and what SVG does not know
        }
        var style = CreateStyle(element, parentStyle);
        if (IsHidden(style) || !_open.Add(element))
        {
            return null;
        }

        try
        {
            GeometryPath? path = null;
            Bitmap? image = null;
            RectF64 imageRect = default;
            var imageTransform = Matrix3x2F64.Identity;
            IReadOnlyList<SvgNode> children = [];
            RectF64? textBounds = null;
            switch (name)
            {
                case "g" or "a" or "switch":
                    children = ReadChildren(element, style, viewport);
                    break;
                case "svg":
                    children = [CreateViewport(element, style, GetRect(element, style, viewport), viewport)];
                    break;
                case "use":
                    children = GetTarget(element) is { } target && ReadUse(element, target, style, viewport) is { } used ? [used] : [];
                    break;
                case "image":
                    image = ReadImage(element, style, viewport, out imageRect, out imageTransform);
                    break;
                case "text":
                    children = ReadText(element, style, viewport, out textBounds);
                    break;
                case "foreignObject":
                    throw new SvgNotSupportedException(name);
                default:
                    path = ReadShape(element, style, viewport);
                    break;
            }
            return new()
            {
                Style = style,
                Transform = GetTransform(style, "transform", viewport),
                Viewport = viewport,
                Path = path,
                PathLength = GetNumber(element, "pathLength"),
                Image = image,
                ImageRect = imageRect,
                ImageTransform = imageTransform,
                Children = children,
                TextBounds = textBounds,
            };
        }
        finally
        {
            _open.Remove(element);
        }
    }

    /// <summary>Reads the shapes of a clip. A <c>use</c> can bring one, but no group.</summary>
    public List<SvgNode> ReadClip(XElement clip, SizeF64 viewport)
    {
        var style = GetStyle(clip);
        return [.. clip.Elements().Where(element => element.Name.Namespace == Namespace).Where(IsShape).Select(element => Read(element, style, viewport)).OfType<SvgNode>()];

        bool IsShape(XElement element)
            => s_shapes.Contains(element.Name.LocalName) || element.Name.LocalName == "text" || (element.Name.LocalName == "use" && GetTarget(element) is { Name.LocalName: not "use" } target && IsShape(target));
    }

    /// <summary>Reads what a step <c>feImage</c> draws: an element as <c>use</c> does it, or an image that fills a rectangle.</summary>
    public SvgNode? ReadStepImage(XElement step, SizeF64 viewport, RectF64 rect)
    {
        var (style, link) = (GetStyle(step), GetLink(step));
        if (link is null || link.StartsWith('#'))
        {
            return GetTarget(step) is { } target ? ReadUse(step, target, style, viewport) : null;
        }
        var image = DecodeImage(link);
        return rect.IsEmpty ? null : new() { Style = style, Viewport = viewport, Image = image, ImageRect = rect, ImageTransform = FitViewBox(step, new(0, 0, image.Width, image.Height), rect) };
    }

    private static string? GetLink(XElement element) => (string?)(element.Attribute("href") ?? element.Attribute(s_link + "href"));

    // The image has to be in the file itself. No other file is read.
    private static Bitmap DecodeImage(string link)
    {
        var start = link.IndexOf(";base64,", StringComparison.Ordinal);
        if (!link.StartsWith("data:", StringComparison.Ordinal) || start < 0)
        {
            throw new SvgNotSupportedException("an image that is not in the file");
        }
        try
        {
            return Bitmap.Decode(Convert.FromBase64String(link[(start + 8)..]));
        }
        catch (BitmapDecodeException e) when (e.Error == BitmapDecodeError.UnknownFormat)
        {
            throw new SvgNotSupportedException("a format of images");
        }
    }

    /// <summary>Reads an element <c>image</c> with its place.</summary>
    private static Bitmap? ReadImage(XElement element, SvgStyle style, SizeF64 viewport, out RectF64 rect, out Matrix3x2F64 transform)
    {
        (rect, transform) = (default, Matrix3x2F64.Identity);
        var image = DecodeImage(GetLink(element) ?? "");

        // One length that is missing follows from the other one
        var (width, height) = (GetLength(element, style, "width", viewport.Width), GetLength(element, style, "height", viewport.Height));
        var size = new SizeF64(width ?? (height ?? image.Height) * image.Width / image.Height, height ?? (width ?? image.Width) * image.Height / image.Width);
        rect = RectF64.FromSize(GetLength(element, style, "x", viewport.Width) ?? 0, GetLength(element, style, "y", viewport.Height) ?? 0, size.Width, size.Height);
        if (rect.IsEmpty)
        {
            return null;
        }
        transform = FitViewBox(element, new(0, 0, image.Width, image.Height), rect);
        return image;
    }

    private SvgNode? ReadUse(XElement use, XElement target, SvgStyle style, SizeF64 viewport)
    {
        var place = Matrix3x2F64.CreateTranslation(GetLength(use, style, "x", viewport.Width) ?? 0, GetLength(use, style, "y", viewport.Height) ?? 0);
        SvgNode? content;
        if (target.Name == Namespace + "symbol" || target.Name == Namespace + "svg")
        {
            // The size of the `use` replaces the one of the element
            var targetStyle = CreateStyle(target, style);
            if (IsHidden(targetStyle) || !_open.Add(target))
            {
                return null;
            }
            var own = GetRect(target, targetStyle, viewport);
            var rect = new RectF64(own.TopLeft, new SizeF64(GetLength(use, style, "width", viewport.Width) ?? own.Width, GetLength(use, style, "height", viewport.Height) ?? own.Height));
            content = new()
            {
                Style = targetStyle,
                Transform = GetTransform(targetStyle, "transform", viewport),
                Viewport = viewport,
                Children = [CreateViewport(target, targetStyle, rect, viewport)],
            };
            _open.Remove(target);
        }
        else
        {
            content = Read(target, style, viewport);
        }
        return content is null ? null : new() { Transform = place, Viewport = viewport, Children = [content] };
    }

    /// <summary>Reads what is in an element with a view of its own.</summary>
    private SvgNode CreateViewport(XElement element, SvgStyle style, RectF64 rect, SizeF64 viewport, bool isClipped = true)
    {
        var viewBox = GetViewBox(element);
        if (rect.IsEmpty || viewBox is { IsEmpty: true })
        {
            return new();
        }
        var size = viewBox?.Size ?? rect.Size;
        return new()
        {
            Transform = viewBox is { } box ? FitViewBox(element, box, rect) : Matrix3x2F64.CreateTranslation((SizeF64)rect.TopLeft),
            View = isClipped && style.GetWord("overflow", "hidden", "scroll", "visible", "auto") is "hidden" or "scroll" ? rect : null,
            Viewport = size,
            Children = ReadChildren(element, style, size),
        };
    }

    /// <summary>Gets the matrix from a <c>viewBox</c> to the rectangle that shows it.</summary>
    public static Matrix3x2F64 FitViewBox(XElement element, RectF64 box, RectF64 rect, string? alignment = null)
    {
        var words = (alignment ?? (string?)element.Attribute("preserveAspectRatio") ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var (x, y) = (rect.Width / box.Width, rect.Height / box.Height);
        var align = words.Length == 0 ? "xMidYMid" : words[0];
        if (align != "none")
        {
            x = y = words is [_, "slice"] ? Math.Max(x, y) : Math.Min(x, y);
        }
        var (left, top) = (rect.Width - box.Width * x, rect.Height - box.Height * y);
        return Matrix3x2F64.CreateTranslation(-box.Left, -box.Top) * Matrix3x2F64.CreateScale(x, y) * Matrix3x2F64.CreateTranslation(
            rect.Left + left * (align.StartsWith("xMin") ? 0 : align.StartsWith("xMax") ? 1 : 0.5), rect.Top + top * (align.EndsWith("YMin") ? 0 : align.EndsWith("YMax") ? 1 : 0.5));
    }

    public static RectF64? GetViewBox(XElement element)
        => (string?)element.Attribute("viewBox") is { } text && SvgText.ParseNumbers(text, out var isWhole) is [var x, var y, >= 0 and var width, >= 0 and var height] && isWhole
            ? RectF64.FromSize(x, y, width, height) : null;

    private static GeometryPath? ReadShape(XElement element, SvgStyle style, SizeF64 viewport)
    {
        var builder = new PathBuilder();
        var (width, height, diagonal) = (viewport.Width, viewport.Height, Math.Sqrt((viewport.Width * viewport.Width + viewport.Height * viewport.Height) / 2));
        double Get(string name, double whole) => GetLength(element, style, name, whole) ?? 0;
        double? GetPositive(string name, double whole) => GetLength(element, style, name, whole) is >= 0 and var value ? value : null; // A negative one is an error
        switch (element.Name.LocalName)
        {
            case "rect":
                var rect = RectF64.FromSize(Get("x", width), Get("y", height), Get("width", width), Get("height", height));
                var (radiusX, radiusY) = (GetPositive("rx", width), GetPositive("ry", height));
                var radius = new SizeF64(Math.Min(radiusX ?? radiusY ?? 0, rect.Width / 2), Math.Min(radiusY ?? radiusX ?? 0, rect.Height / 2));
                return rect.IsEmpty ? null : (radius.IsEmpty ? builder.AddRect(rect) : builder.AddRoundedRect(new(rect, radius))).Build();
            case "circle" or "ellipse":
                var isCircle = element.Name.LocalName == "circle";
                var (x, y) = isCircle ? (GetPositive("r", diagonal), null) : (GetPositive("rx", width), GetPositive("ry", height));
                var center = new PointF64(Get("cx", width), Get("cy", height));
                var half = new SizeF64(x ?? y ?? 0, y ?? x ?? 0);
                return half.IsEmpty ? null : builder.AddEllipse(new(center - half, center + half)).Build();
            case "line":
                return builder.MoveTo(new(Get("x1", width), Get("y1", height))).LineTo(new(Get("x2", width), Get("y2", height))).Build();
            case "polyline" or "polygon":
                var numbers = SvgText.ParseNumbers((string?)element.Attribute("points") ?? "", out _);
                if (numbers.Length < 4)
                {
                    return null;
                }
                builder.MoveTo(new(numbers[0], numbers[1]));
                for (var i = 2; i + 1 < numbers.Length; i += 2)
                {
                    builder.LineTo(new(numbers[i], numbers[i + 1]));
                }
                return (element.Name.LocalName == "polygon" ? builder.Close() : builder).Build();
            default:
                GeometryPath.TryParse((string?)element.Attribute("d") ?? "", out var path); // What is before an error is drawn
                return path;
        }
    }

    private RectF64 GetRect(XElement element, SvgStyle style, SizeF64 viewport)
        => RectF64.FromSize(GetLength(element, style, "x", viewport.Width) ?? 0, GetLength(element, style, "y", viewport.Height) ?? 0,
            GetLength(element, style, "width", viewport.Width) ?? viewport.Width, GetLength(element, style, "height", viewport.Height) ?? viewport.Height);

    /// <summary>Gets an attribute with a length, or <c>null</c> if it is missing or wrong.</summary>
    public static double? GetLength(XElement element, SvgStyle style, string name, double whole)
        => (string?)element.Attribute(name) is { } text && SvgText.TryParseLength(text, style.FontSize, whole, out var value) ? value : null;

    private static double? GetNumber(XElement element, string name)
        => (string?)element.Attribute(name) is { } text && SvgText.ParseNumbers(text, out var isWhole) is [var value] && isWhole ? value : null;

    private SvgStyle CreateStyle(XElement element, SvgStyle? parent) => new(parent, _sheet.GetValues(element));

    private static bool IsHidden(SvgStyle style) => style.GetWord("display", "inline", "none") == "none";

    /// <summary>Gets whether an element is for a program without extensions, whose user reads British and American English.</summary>
    private static bool Passes(XElement element)
        => element.Attribute("requiredExtensions") is null
           && ((string?)element.Attribute("systemLanguage") is not { } languages || languages.Split(',').Any(language => (language.Trim() + "-").StartsWith("en-", StringComparison.OrdinalIgnoreCase)));
}
