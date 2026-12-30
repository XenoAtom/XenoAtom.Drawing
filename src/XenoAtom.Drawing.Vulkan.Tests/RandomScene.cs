using System.Numerics;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Testing.Filters;
using XenoAtom.Drawing.Tests;
using XenoAtom.Drawing.Text;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>What a <see cref="RandomScene"/> can have, besides shapes in one color.</summary>
[Flags]
public enum RandomSceneParts
{
    None = 0,
    Gradients = 1,
    Images = 2,
    Text = 4,
    Shadows = 8,
    Clips = 16,
    Layers = 32,
    Modes = 64,
    Seamless = 128,
    Pictures = 256,
    LongPaths = 512,
    Filters = 1024,
    Backdrops = 2048,

    /// <summary>Half of the paths come as a <see cref="PathBuilder"/>, whose points the recorder copies. Nothing else changes, also no pixel.</summary>
    Copies = 16384,

    /// <summary>Images and patterns with a tint, a part of the image, or sharp squares. Nothing else of a scene with <see cref="Images"/> changes.</summary>
    RareImages = 262144,

    /// <summary>Half of the clips by a path get several shapes. Nothing else of a scene with <see cref="Clips"/> changes.</summary>
    ClipShapes = 524288,

    /// <summary>A third of the shapes, clips, layers and pictures is in a scope with sharp edges. Nothing else changes.</summary>
    SharpEdges = 1048576,

    AnyImages = Images | RareImages,

    All = 4095 | Copies | RareImages | ClipShapes | SharpEdges,

    /// <summary>Images whose content changes, besides those of <see cref="Images"/>. They are not in <see cref="All"/>, so that its scenes stay the same.</summary>
    Slots = 4096,

    /// <summary>Pictures that are shown as images, some of them in each other. They are not in <see cref="All"/> either, and need <see cref="Images"/>.</summary>
    PictureImages = 8192,

    /// <summary>Text with options of its own, or with vertical lines. It is not in <see cref="All"/> either.</summary>
    TextLooks = 32768,

    /// <summary>Layers with a graph of steps in the place of <see cref="Filters"/>. They are not in <see cref="All"/> either.</summary>
    FilterGraphs = 65536,

    /// <summary>Layers with a graph of steps for what is below them. They are not in <see cref="All"/> either.</summary>
    LayerBackdrops = 131072,

    /// <summary>Half of the layers mix in a space of their own. Nothing else changes. They are not in <see cref="All"/> either.</summary>
    LayerSpaces = 2097152,
}

/// <summary>Random objects that are drawn over each other, and change from frame to frame as in an application: what stays keeps its objects.</summary>
internal sealed class RandomScene
{
    private const int MaxDepth = 3;

    private static readonly Lazy<GlyphRun[]> s_runs = new(() =>
    [
        .. from size in (double[])[9, 12.5, 24, 70] select GlyphRenderingTests.CreateRun(TestFonts.NotoSans, "Hamburgefonstiv 0123", size),
        .. from size in (double[])[15, 30] select GlyphRenderingTests.Turn(GlyphRenderingTests.CreateRun(TestFonts.NotoSans, "Hamburgefonstiv 0123", size), i => i * 0.3),
    ]);

    private static readonly Lazy<GlyphRun[]> s_verticalRuns = new(() =>
    [
        .. from size in (double[])[11, 16.5, 27, 70]
           let run = GlyphRenderingTests.CreateRun(TestFonts.NotoSans, "Hamburgefonstiv", size)
           select new GlyphRun(run.Source, size, run.Glyphs, [.. Enumerable.Range(0, run.Count).Select(i => new PointF64(0, i * size * 0.9))]) { IsVertical = true },
    ]);

    private readonly Random _random;
    private readonly Size32 _size;
    private readonly RandomSceneParts _parts;
    private readonly WritableBitmap _live;
    private readonly ImageSource[] _images;
    private readonly ImageSlot[] _slots = [];
    private readonly Group _root = new() { Kind = GroupKind.Root };

    /// <summary>Creates a scene.</summary>
    /// <param name="seed">The same number gives the same scene, with the same changes.</param>
    /// <param name="size">The pixels where the objects are. Some reach beyond them.</param>
    /// <param name="count">The number of objects.</param>
    /// <param name="parts">What it can have.</param>
    public RandomScene(int seed, Size32 size, int count, RandomSceneParts parts)
    {
        (_random, _size, _parts) = (new(seed), size, parts);
        _live = new(TestImages.CreateSmooth(_random, new(40, 30), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight));
        _images =
        [
            _live, TestImages.CreateSmooth(_random, new(300, 200), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque),
            TestImages.CreateRandom(_random, new(7, 5), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight),
        ];
        if (Has(RandomSceneParts.Slots))
        {
            _slots = [new(new(40, 30)), new(new(150, 100)), new(new(7, 9))];
            _images = [.. _images, .. _slots, .. _slots];
        }
        for (var i = 0; i < 6 && Has(RandomSceneParts.PictureImages); i++)
        {
            _images = [.. _images, CreatePictureImage()]; // It can show those before it
        }
        for (var i = 0; i < count; i++)
        {
            _root.Items.Add(CreateItem(0));
        }
    }

    /// <summary>Gets what it has had until now. A part that it can have is not in each scene.</summary>
    public RandomSceneParts Used { get; private set; }

    /// <summary>Gets or sets whether the glyphs are drawn as spans, which the recorder copies. This changes no pixel.</summary>
    public bool HasSpans { get; set; }

    /// <summary>Draws all objects.</summary>
    public void Record(PictureRecorder recorder) => _root.Draw(recorder);

    /// <summary>Draws the first shapes, and no group without one of them. A picture that is drawn twice has its shapes twice.</summary>
    /// <param name="recorder">What gets them.</param>
    /// <param name="left">How many shapes to draw. It gets how many of them are left after all of the scene.</param>
    public void RecordFirst(PictureRecorder recorder, ref int left) => _root.DrawFirst(recorder, ref left);

    /// <summary>Changes one thing, somewhere.</summary>
    /// <returns>What has changed, for messages.</returns>
    public string Change()
    {
        var (group, depth) = (_root, 0);
        while (true)
        {
            group.Picture = null;
            var inner = group.Items.OfType<Group>().ToArray();
            if (inner.Length == 0 || _random.Next(2) == 0)
            {
                break;
            }
            (group, depth) = (inner[_random.Next(inner.Length)], depth + 1);
        }
        var (items, index) = (group.Items, _random.Next(group.Items.Count));
        switch (_random.Next(8))
        {
            case 0 or 1 when items.Count > 1:
                items.RemoveAt(index);
                return $"removed {index} from {group.Kind}";
            case 2 when items.Count > 1:
                var other = _random.Next(items.Count);
                (items[index], items[other]) = (items[other], items[index]);
                return $"swapped {index} and {other} in {group.Kind}";
            case 3 when group.Kind != GroupKind.Root:
                SetValues(group);
                return $"changed {group.Kind}";
            case 4 or 5 when Has(RandomSceneParts.Slots) && _random.Next(3) != 0:
                // Another image or none, another part of the same one, or a slot, sometimes itself
                var slot = _slots[_random.Next(_slots.Length)];
                var content = _random.Next(6) == 0 ? null : _random.Next(3) == 0 ? slot.GetContent(out _) : _images[_random.Next(_images.Length)];
                var size = content?.Size ?? default;
                var valid = _random.Next(2) == 0 ? new(Point32.Zero, size) : new Rect32(0, 0, size.Width, _random.Next(size.Height + 1));
                slot.SetContent(content, valid);
                return $"slot of {slot.Size} has {valid} of {content}";
            case 4 or 5 when Has(RandomSceneParts.Images):
                var part = TestImages.CreateRandom(_random, new(_random.Next(1, 9), _random.Next(1, 9)), _live.Format, _live.Alpha);
                _live.Write(Rect32.FromSize(_random.Next(_live.Width - part.Width), _random.Next(_live.Height - part.Height), part.Width, part.Height), part.Pixels, part.Stride);
                return "wrote to the bitmap";
            case 6 when items.Count > 1:
                items[index] = CreateItem(depth);
                return $"replaced {index} in {group.Kind}";
            default:
                items.Insert(index, CreateItem(depth));
                return $"added {index} to {group.Kind}";
        }
    }

    private bool Has(RandomSceneParts parts) => (_parts & parts) != 0;

    private void Use(RandomSceneParts parts, bool isUsed = true) => Used |= isUsed ? parts : RandomSceneParts.None;

    private double Next(double from, double to) => from + _random.NextDouble() * (to - from);

    private PointF64 NextPoint() => new(Next(-10, _size.Width + 10), Next(-10, _size.Height + 10));

    private Color NextColor() => Color.FromLinear((float)Next(0, 1), (float)Next(0, 1), (float)Next(0, 1), _random.Next(2) == 0 ? 1 : (float)Next(0, 1));

    private RectF64 NextRect(PointF64 center, double size)
    {
        var (width, height) = (Next(1, size), Next(1, size));
        var rect = new RectF64(center.X - width, center.Y - height, center.X + width, center.Y + height);
        return _random.Next(2) == 0 ? new(Math.Round(rect.Left), Math.Round(rect.Top), Math.Round(rect.Right), Math.Round(rect.Bottom)) : rect;
    }

    private GeometryPath NextPath(PointF64 center, double size)
    {
        var path = new PathBuilder().MoveTo(Near());
        for (var i = _random.Next(2, 7); i > 0; i--)
        {
            _ = _random.Next(2) == 0 ? path.LineTo(Near()) : path.CubicTo(Near(), Near(), Near());
        }
        return path.Close().Build();

        PointF64 Near() => new(center.X + Next(-size, size), center.Y + Next(-size, size));
    }

    // Curves that are many times as long as the scene is wide, cross it near a point and leave it again. They are small, and the matrix makes them that large.
    private (GeometryPath Path, Matrix3x2F64 Matrix, double Scale) NextLongPath(PointF64 center)
    {
        Use(RandomSceneParts.LongPaths);
        var scale = Next(20, 200);
        var size = Next(5, 40) * _size.Width / scale;
        var start = Far();
        var path = new PathBuilder().MoveTo(start);
        for (var i = _random.Next(1, 4); i > 0; i--)
        {
            // The second control point is where the curve goes through the inner point at t.
            var (control, end, inner, t) = (Far(), Far(), new PointF64(center.X + Next(-60, 60) / scale, center.Y + Next(-60, 60) / scale), Next(0.3, 0.7));
            path.CubicTo(control, new(Solve(start.X, control.X, end.X, inner.X, t), Solve(start.Y, control.Y, end.Y, inner.Y, t)), end);
            start = end;
        }
        var matrix = Matrix3x2F64.CreateTranslation(-center.X, -center.Y) * Matrix3x2F64.CreateScale(scale) * Matrix3x2F64.CreateRotation(Next(-3, 3)) * Matrix3x2F64.CreateTranslation(center.X, center.Y);
        return (path.Close().Build(), matrix, scale);

        PointF64 Far() => new(center.X + Next(-size, size), center.Y + Next(-size, size));

        static double Solve(double start, double control, double end, double inner, double t)
        {
            var u = 1 - t;
            return (inner - u * u * u * start - 3 * u * u * t * control - t * t * t * end) / (3 * u * t * t);
        }
    }

    private Paint NextPaint(PointF64 center, double size)
    {
        if (Has(RandomSceneParts.AnyImages) && _random.Next(5) == 0)
        {
            Use(RandomSceneParts.Images);
            var image = _images[_random.Next(_images.Length)];
            var isRare = IsRare(center, out var number, out var part, image);
            return new ImagePattern(image)
            {
                Source = isRare && number % 3 != 0 ? part : null,
                Filter = isRare && number % 3 != 1 ? ImageFilter.Pixelated : ImageFilter.LinearMipmap,
                Transform = Matrix3x2F64.CreateScale(Next(0.2, 3)) * Matrix3x2F64.CreateTranslation(center.X, center.Y),
                TileX = (ImageTile)_random.Next(3),
                TileY = (ImageTile)_random.Next(3),
            };
        }
        if (!Has(RandomSceneParts.Gradients) || _random.Next(2) == 0)
        {
            return NextColor();
        }
        Use(RandomSceneParts.Gradients);
        var stops = new GradientStop[_random.Next(2, 5)];
        for (var i = 0; i < stops.Length; i++)
        {
            stops[i] = new((double)i / (stops.Length - 1), NextColor());
        }
        var spread = (GradientSpread)_random.Next(3);

        // Half of them have the defaults, and the others everything of CSS. This is no random number either.
        var kind = (int)Math.Abs(center.X * 97 % 192);
        var (space, direction, isSeparate) = kind >= 96 ? (ColorSpace.Oklab, HueDirection.Shorter, false) : ((ColorSpace)(kind % 12), (HueDirection)(kind / 12 % 4), kind >= 48);
        if (kind is < 96 and > 32)
        {
            stops[0] = stops[0] with { MiddleOffset = kind / 120.0 };
        }
        return _random.Next(3) switch
        {
            0 => new LinearGradient(new(center.X - Next(0, size), center.Y), new(center.X + Next(1, size), center.Y + Next(-size, size)), stops)
                { Spread = spread, Interpolation = space, HueDirection = direction, IsAlphaSeparate = isSeparate },
            1 => new RadialGradient(center, Next(1, size), stops) { Spread = spread, Interpolation = space, HueDirection = direction, IsAlphaSeparate = isSeparate },
            _ => new SweepGradient(center, kind % 7, stops) { Spread = spread, Interpolation = space, HueDirection = direction, IsAlphaSeparate = isSeparate },
        };
    }

    // From 0 to 95. This is not one of the random numbers, so that all shapes of a scene stay the same with a new part.
    private static int GetNumber(PointF64 center) => (int)Math.Abs(center.X * 83 % 96);

    private bool IsSharp(PointF64 center)
    {
        var isSharp = Has(RandomSceneParts.SharpEdges) && GetNumber(center) % 3 == 0;
        Use(RandomSceneParts.SharpEdges, isSharp);
        return isSharp;
    }

    // Every second image is a rare one.
    private bool IsRare(PointF64 center, out int number, out RectF64 part, ImageSource image)
    {
        number = GetNumber(center);
        part = new(image.Size.Width * 0.2, image.Size.Height * 0.1, image.Size.Width * 0.7, image.Size.Height * 0.8);
        part = number % 4 < 2 ? part.RoundOut() : part;
        var isRare = Has(RandomSceneParts.RareImages) && number >= 48;
        Use(RandomSceneParts.RareImages, isRare);
        return isRare;
    }

    // Around a point, so that the object stays near its place.
    private Matrix3x2F64 NextMatrix(PointF64 center) => _random.Next(6) switch
    {
        0 => Matrix3x2F64.CreateTranslation(_random.Next(-20, 20), _random.Next(-20, 20)),
        1 => Matrix3x2F64.CreateTranslation(-center.X, -center.Y) * Matrix3x2F64.CreateRotation(Next(-0.5, 0.5)) * Matrix3x2F64.CreateScale(Next(0.5, 1.5)) * Matrix3x2F64.CreateTranslation(center.X, center.Y),
        2 => Matrix3x2F64.CreateTranslation(-center.X, -center.Y) * Matrix3x2F64.CreateScale(Next(0.5, 1.5), Next(0.5, 1.5)) * Matrix3x2F64.CreateRotation(Next(-3, 3)) * Matrix3x2F64.CreateTranslation(center.X, center.Y),
        _ => Matrix3x2F64.Identity,
    };

    private PictureImage CreatePictureImage()
    {
        var recorder = new PictureRecorder();
        for (var i = 0; i < 3; i++)
        {
            CreateShape()(recorder);
        }
        recorder.DrawImage(_images[_random.Next(_images.Length)], NextRect(NextPoint(), 60), NextMatrix(NextPoint()));
        var center = new PointF64(Next(0.3, 0.7) * _size.Width, Next(0.3, 0.7) * _size.Height);
        return new(recorder.Finish(), new(center.X - 60, center.Y - 50, center.X + 60, center.Y + 50), new(_random.Next(1, 300), _random.Next(1, 200)));
    }

    private Item CreateItem(int depth)
    {
        GroupKind[] kinds =
        [
            .. Has(RandomSceneParts.Clips) ? (GroupKind[])[GroupKind.ClipRect, GroupKind.ClipPath, GroupKind.ClipOut] : Has(RandomSceneParts.ClipShapes) ? [GroupKind.ClipPath] : [],
            .. Has(RandomSceneParts.Layers | RandomSceneParts.Modes | RandomSceneParts.Seamless | RandomSceneParts.Filters | RandomSceneParts.FilterGraphs | RandomSceneParts.LayerBackdrops | RandomSceneParts.LayerSpaces) ? (GroupKind[])[GroupKind.Layer, GroupKind.Layer] : [],
            .. Has(RandomSceneParts.Pictures) ? (GroupKind[])[GroupKind.Picture] : [],
        ];
        if (depth == MaxDepth || kinds.Length == 0 || _random.Next(3) != 0)
        {
            return new Shape { DrawShape = CreateShape() };
        }
        var group = new Group { Kind = kinds[_random.Next(kinds.Length)] };
        Use(group.Kind switch { GroupKind.Layer => RandomSceneParts.Layers, GroupKind.Picture => RandomSceneParts.Pictures, _ => RandomSceneParts.Clips });
        SetValues(group);
        for (var i = _random.Next(1, 5); i > 0; i--)
        {
            group.Items.Add(CreateItem(depth + 1));
        }
        return group;
    }

    private void SetValues(Group group)
    {
        var center = NextPoint();
        group.Rect = NextRect(center, 100);
        group.Rectangle = new PathBuilder().AddRect(group.Rect).Build();
        group.Path = NextPath(center, 150);
        group.Matrix = NextMatrix(center);
        if (Has(RandomSceneParts.LongPaths) && group.Kind != GroupKind.Layer && _random.Next(4) == 0)
        {
            (group.Path, group.Matrix, _) = NextLongPath(center);
        }
        group.CopiedPath = group.Kind == GroupKind.ClipPath && IsCopied(group.Path) ? new PathBuilder().AddPath(group.Path) : null;
        group.HasSeveralShapes = group.Kind == GroupKind.ClipPath && Has(RandomSceneParts.ClipShapes) && GetNumber(center) % 2 == 0;
        Use(RandomSceneParts.ClipShapes, group.HasSeveralShapes);
        group.HasSharpEdges = IsSharp(center);
        group.Options = new()
        {
            Opacity = _random.Next(3) == 0 ? 1 : (float)Next(0.1, 1),
            BlendMode = Has(RandomSceneParts.Modes) && _random.Next(2) == 0 ? (BlendMode)_random.Next((int)BlendMode.Luminosity + 1) : BlendMode.SourceOver,
            IsSeamless = Has(RandomSceneParts.Seamless) && _random.Next(2) == 0,
            IsCutOnce = _random.Next(2) == 0,
            Blur = Has(RandomSceneParts.Filters) ? NextBlur() : 0,
            ColorMatrix = Has(RandomSceneParts.Filters) ? NextColorMatrix() : null,
        };
        if (Has(RandomSceneParts.FilterGraphs) && _random.Next(3) != 0)
        {
            group.Options = group.Options with { Blur = 0, ColorMatrix = null, Filter = RandomFilters.CreateAny(_random.NextDouble, 4, 30, 15, NextRect(center, 120), new(1, 1)) };
        }
        if (Has(RandomSceneParts.LayerBackdrops) && _random.Next(3) != 0)
        {
            group.Options = group.Options with { BackdropFilter = RandomFilters.CreateAny(_random.NextDouble, 3, 30, 15, NextRect(center, 120), new(1, 1)), BackdropArea = new(NextRect(center, 80), Next(0, 20)) };
        }
        else if (Has(RandomSceneParts.LayerBackdrops))
        {
            group.Options = group.Options with { IsOpenToBackdrops = true, Opacity = 1 };
        }
        if (Has(RandomSceneParts.LayerSpaces) && GetNumber(center) is < 48 and var number)
        {
            group.Options = group.Options with { BlendSpace = (BlendSpace)(number % 3) };
        }
        if (group.Kind == GroupKind.Layer)
        {
            Use(RandomSceneParts.LayerSpaces, group.Options.BlendSpace is not null);
            Use(RandomSceneParts.LayerBackdrops, group.Options.BackdropFilter is not null);
            Use(RandomSceneParts.FilterGraphs, group.Options.Filter is not null);
            Use(RandomSceneParts.Modes, group.Options.BlendMode != BlendMode.SourceOver);
            Use(RandomSceneParts.Seamless, group.Options.IsSeamless);
            Use(RandomSceneParts.Filters, group.Options.Blur > 0 || group.Options.ColorMatrix is not null);
        }
        group.Picture = null;
    }

    private double NextBlur() => _random.Next(3) == 0 ? 0 : Math.Exp(Next(0, 4));

    private ColorMatrix? NextColorMatrix() => _random.Next(8) switch
    {
        < 3 => ColorMatrix.CreateSaturation(Next(0, 2)),
        3 => new(new(0, 1, 0, 0.2f), Vector4.UnitY, Vector4.UnitZ, new(0.3f, 0, 0, 0.8f), new(0.1f, 0, 0, (float)Next(-0.2, 0.3))), // It reads the alpha, and can fill what is empty
        _ => null,
    };

    // Not a random number, so that a scene is the same one with and without copies.
    private bool IsCopied(GeometryPath path)
    {
        var isCopied = Has(RandomSceneParts.Copies) && path.Verbs.Length % 2 == 0;
        Use(RandomSceneParts.Copies, isCopied);
        return isCopied;
    }

    private Action<PictureRecorder> DrawFill(GeometryPath path, FillRule rule, Paint paint, Matrix3x2F64 matrix)
    {
        if (!IsCopied(path))
        {
            return recorder => recorder.Fill(path, rule, paint, matrix);
        }
        var builder = new PathBuilder().AddPath(path); // One for all frames, so that a frame allocates nothing
        return recorder => recorder.Fill(builder, rule, paint, matrix);
    }

    private Action<PictureRecorder> DrawStroke(GeometryPath path, Stroke stroke, Paint paint, Matrix3x2F64 matrix)
    {
        if (!IsCopied(path))
        {
            return recorder => recorder.Stroke(path, stroke, paint, matrix);
        }
        var builder = new PathBuilder().AddPath(path);
        return recorder => recorder.Stroke(builder, stroke, paint, matrix);
    }

    private Action<PictureRecorder> CreateShape()
    {
        var center = NextPoint();
        var draw = CreateShape(center);
        if (!IsSharp(center))
        {
            return draw;
        }
        return recorder =>
        {
            using (recorder.SharpEdges())
            {
                draw(recorder);
            }
        };
    }

    private Action<PictureRecorder> CreateShape(PointF64 center)
    {
        if (Has(RandomSceneParts.Backdrops) && _random.Next(6) == 0)
        {
            Use(RandomSceneParts.Backdrops);
            var (area, backdrop, turn) = (NextRect(center, 60), new Backdrop { Blur = NextBlur(), ColorMatrix = NextColorMatrix() }, NextMatrix(center));
            return recorder => recorder.DrawBackdrop(new RoundedRectF64(area, 5), backdrop, turn);
        }
        var size = _random.Next(4) == 0 ? 120 : 30;
        var (rect, paint, matrix) = (NextRect(center, size), NextPaint(center, size), NextMatrix(center));
        var stroke = new Stroke(_random.Next(4) == 0 ? 0 : Next(0.5, 8)) { Join = (LineJoin)_random.Next(3), Cap = (LineCap)_random.Next(3), Dashes = _random.Next(4) == 0 ? [3, 2] : [] };
        if (Has(RandomSceneParts.LongPaths) && _random.Next(4) == 0)
        {
            (var longPath, matrix, var scale) = NextLongPath(center);
            var (longStroke, rule) = (stroke with { Width = Next(2, 30) / scale, Dashes = _random.Next(3) != 0 ? [Next(10, 60) / scale, Next(5, 30) / scale] : [] }, (FillRule)_random.Next(2));
            return _random.Next(3) == 0 ? DrawFill(longPath, rule, paint, matrix) : DrawStroke(longPath, longStroke, paint, matrix);
        }
        var kind = _random.Next(14);
        if (kind is 9 or 10 && !Has(RandomSceneParts.Text | RandomSceneParts.TextLooks) || kind is 11 or 12 && !Has(RandomSceneParts.AnyImages) || kind == 13 && !Has(RandomSceneParts.Shadows))
        {
            kind = _random.Next(9);
        }
        switch (kind)
        {
            case 0 or 1:
                return recorder => recorder.FillRect(rect, paint, matrix);
            case 2:
                var rounded = new RoundedRectF64(rect, new SizeF64(Next(0, 20), Next(0, 20)));
                return recorder => recorder.FillRoundedRect(rounded, paint, matrix);
            case 3:
                return recorder => recorder.FillEllipse(rect, paint, matrix);
            case 4:
                return recorder => recorder.StrokeRect(rect, stroke, paint, matrix);
            case 5:
                var to = _random.Next(2) == 0 ? new(rect.Right, rect.Top) : rect.BottomRight;
                return recorder => recorder.StrokeLine(rect.TopLeft, to, stroke, paint, matrix);
            case 6 or 7:
                var (path, fillRule) = (NextPath(center, size), (FillRule)_random.Next(2));
                return DrawFill(path, fillRule, paint, matrix);
            case 8:
                var line = NextPath(center, size);
                return DrawStroke(line, stroke, paint, matrix);
            case 9 or 10:
                Use(RandomSceneParts.Text);
                var run = s_runs.Value[_random.Next(s_runs.Value.Length)];
                matrix *= Matrix3x2F64.CreateTranslation(center.X - 40, center.Y);
                if (Has(RandomSceneParts.TextLooks) && _random.Next(3) != 0)
                {
                    Use(RandomSceneParts.TextLooks);
                    var look = new GlyphOptions { IsGray = _random.Next(2) == 0, IsExact = _random.Next(2) == 0 };
                    run = _random.Next(2) == 0 ? run : s_verticalRuns.Value[_random.Next(s_verticalRuns.Value.Length)];
                    return recorder => DrawGlyphs(recorder, run, paint, look, matrix);
                }
                return recorder => DrawGlyphs(recorder, run, paint, default, matrix);
            case 11 or 12:
                Use(RandomSceneParts.Images);
                var image = _images[_random.Next(_images.Length)];
                var options = new ImageOptions { Opacity = _random.Next(2) == 0 ? 1 : 0.6f, Filter = (ImageFilter)_random.Next(2), NineSliceCenter = _random.Next(3) == 0 ? new(2, 2, 4, 3) : null };
                if (IsRare(center, out var number, out var part, image))
                {
                    options = options with
                    {
                        TintColor = number % 3 == 0 ? null : Color.FromSrgb((byte)(number * 2), 120, (byte)(200 - number)).WithAlpha(number % 5 == 0 ? 0.5f : 1),
                        Source = number % 4 == 0 || options.NineSliceCenter is not null ? null : part,
                        ReadsBesideSource = number % 8 < 4,
                        Filter = number % 3 == 1 ? options.Filter : ImageFilter.Pixelated,
                    };
                }
                return recorder => recorder.DrawImage(image, rect, options, matrix);
            default:
                Use(RandomSceneParts.Shadows);
                var shadow = new Shadow { Color = NextColor(), Offset = new(Next(-5, 5), Next(-5, 5)), Blur = Next(0, 25), Spread = Next(-3, 3), IsInner = _random.Next(3) == 0 };
                return recorder => recorder.DrawShadow(new(rect, new SizeF64(6, 6)), shadow, matrix);
        }
    }

    private void DrawGlyphs(PictureRecorder recorder, GlyphRun run, Paint paint, GlyphOptions options, in Matrix3x2F64 matrix)
    {
        if (HasSpans)
        {
            recorder.DrawGlyphs(GlyphRenderingTests.ToSpan(run), paint, options, matrix);
        }
        else
        {
            recorder.DrawGlyphs(run, paint, options, matrix);
        }
    }

    private enum GroupKind
    {
        Root,
        ClipRect,
        ClipPath,
        ClipOut,
        Layer,
        Picture,
    }

    private abstract class Item
    {
        public abstract void Draw(PictureRecorder recorder);

        public abstract void DrawFirst(PictureRecorder recorder, ref int left);
    }

    private sealed class Shape : Item
    {
        public required Action<PictureRecorder> DrawShape;

        public override void Draw(PictureRecorder recorder) => DrawShape(recorder);

        public override void DrawFirst(PictureRecorder recorder, ref int left)
        {
            DrawShape(recorder);
            left--;
        }
    }

    private sealed class Group : Item
    {
        public required GroupKind Kind;
        public readonly List<Item> Items = [];
        public RectF64 Rect;
        public GeometryPath? Path;
        public GeometryPath? Rectangle;
        public PathBuilder? CopiedPath;
        public bool HasSeveralShapes;
        public bool HasSharpEdges;
        public Matrix3x2F64 Matrix;
        public LayerOptions Options;

        /// <summary>The items, until one of them changes.</summary>
        public Picture? Picture;

        public override void Draw(PictureRecorder recorder)
        {
            using var edges = HasSharpEdges ? recorder.SharpEdges() : default;
            if (Kind == GroupKind.Picture)
            {
                if (Picture is null)
                {
                    var inner = new PictureRecorder();
                    DrawItems(inner);
                    Picture = inner.Finish();
                }
                recorder.Draw(Picture);
                recorder.Draw(Picture, Matrix);
                return;
            }
            using var scope = Begin(recorder);
            DrawItems(recorder);
        }

        public override void DrawFirst(PictureRecorder recorder, ref int left)
        {
            using var edges = HasSharpEdges ? recorder.SharpEdges() : default;
            if (Kind != GroupKind.Picture)
            {
                using var scope = Begin(recorder);
                DrawFirstItems(recorder, ref left);
                return;
            }
            for (var i = 0; i < 2 && left > 0; i++)
            {
                var inner = new PictureRecorder();
                DrawFirstItems(inner, ref left);
                recorder.Draw(inner.Finish(), i == 0 ? Matrix3x2F64.Identity : Matrix);
            }
        }

        private void DrawFirstItems(PictureRecorder recorder, ref int left)
        {
            foreach (var item in Items)
            {
                if (left <= 0)
                {
                    break;
                }
                item.DrawFirst(recorder, ref left);
            }
        }

        private RecordingScope Begin(PictureRecorder recorder) => Kind switch
        {
            GroupKind.ClipRect => recorder.Clip(Rect, Matrix),
            GroupKind.ClipPath when HasSeveralShapes => recorder.Clip([new(Path!) { FillRule = FillRule.EvenOdd }, new(Rectangle!), new(Path!) { Transform = Matrix }], Matrix),
            GroupKind.ClipPath when CopiedPath is not null => recorder.Clip(CopiedPath, FillRule.EvenOdd, Matrix),
            GroupKind.ClipPath => recorder.Clip(Path!, FillRule.EvenOdd, Matrix),
            GroupKind.ClipOut => recorder.ClipOut(Rect, Matrix),
            GroupKind.Layer => recorder.Layer(Options, Matrix),
            _ => default,
        };

        private void DrawItems(PictureRecorder recorder)
        {
            foreach (var item in Items)
            {
                item.Draw(recorder);
            }
        }
    }
}
