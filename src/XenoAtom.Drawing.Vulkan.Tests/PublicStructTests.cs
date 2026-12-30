using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Text;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>
/// Compares values of all public structs, here because only this project sees all packages. A struct without an equality of its own has the one of
/// .NET, which throws for a field that is an inline array. A record, a dictionary or a property of a GUI would then throw too.
/// </summary>
[TestClass]
public sealed class PublicStructTests
{
    // One value of each struct, where each property that can be set differs from the default. Only a ref struct cannot be compared.
    private static readonly object[] s_values = CreateValues();

    [TestMethod]
    public void TheList_HasAllStructs()
    {
        var types = new[] { typeof(Color), typeof(Picture), typeof(TextLayout), typeof(VulkanRenderer) }
            .SelectMany(static type => type.Assembly.GetExportedTypes())
            .Where(static type => type is { IsValueType: true, IsEnum: false, IsByRefLike: false });
        CollectionAssert.AreEquivalent(types.ToArray(), Array.ConvertAll(s_values, static value => value.GetType()));
    }

    /// <summary>
    /// A struct without a reference can be used with <c>stackalloc</c> and as an unmanaged type argument. So none of the others may get one after a release.
    /// </summary>
    [TestMethod]
    public void OnlySomeStructs_HaveAReference()
    {
        Type[] expected =
        [
            typeof(ClipShape), typeof(ColorCurve), typeof(FilterChange), typeof(FontOptions), typeof(LayerOptions), typeof(LineBreakOptions), typeof(LineBreakPart), typeof(Paint), typeof(RecordingScope), typeof(RenderOptions),
            typeof(ShapedText), typeof(ShapingOptions), typeof(Stroke), typeof(SurfaceRead), typeof(TextRun), typeof(VideoFormat), typeof(VideoTextures),
            typeof(VisibleImage),
        ];
        var method = typeof(RuntimeHelpers).GetMethod(nameof(RuntimeHelpers.IsReferenceOrContainsReferences))!;
        CollectionAssert.AreEquivalent(expected, s_values.Select(static value => value.GetType()).Where(type => (bool)method.MakeGenericMethod(type).Invoke(null, null)!).ToArray());
    }

    [TestMethod]
    public void EachStruct_CanBeComparedAndWritten() => ForEach(nameof(Compare));

    [TestMethod]
    public void EachProperty_Counts() => ForEach(nameof(CompareProperties));

    /// <summary>So <c>default</c>, <c>new T()</c>, <c>new T { … }</c> and <c>new T(…)</c> agree about what was not set.</summary>
    [TestMethod]
    public void AConstructor_SetsOnlyWhatItTakes() => ForEach(nameof(CompareConstructors));

    /// <summary>A property that is set to its default is the same as one that is not set.</summary>
    [TestMethod]
    public void ADefaultThatIsSet_IsEqualToTheDefault() => ForEach(nameof(CompareDefaults));

    [TestMethod]
    public void EachNumber_IsReadAsItWasSet() => ForEach(nameof(CompareNumbers));

    [TestMethod]
    public void AValueWithNaN_IsEqualToItself() => ForEach(nameof(CompareNaN));

    [TestMethod]
    public void AnEqualityOfItsOwn_AllocatesNothing() => ForEach(nameof(CheckAllocations));

    private static void Compare<T>(T filled) where T : struct
    {
        foreach (var value in (T[])[default, filled])
        {
            var copy = value;
            Assert.IsTrue(EqualityComparer<T>.Default.Equals(value, copy), $"{typeof(T)}");
            Assert.IsTrue(value.Equals((object)copy), $"{typeof(T)}");
            Assert.IsFalse(value.Equals(null), $"{typeof(T)}");
            Assert.AreEqual(value.GetHashCode(), copy.GetHashCode(), $"{typeof(T)}");
            Assert.IsNotNull(value.ToString(), $"{typeof(T)}");
        }
        Assert.IsFalse(EqualityComparer<T>.Default.Equals(default, filled), $"{typeof(T)}");
        Assert.IsFalse(filled.Equals((object)default(T)), $"{typeof(T)}");

        // A type has both operators or none.
        if (typeof(T).GetMethod("op_Equality") is { } equal)
        {
            var differ = typeof(T).GetMethod("op_Inequality")!;
            Assert.IsTrue((bool)equal.Invoke(null, [filled, filled])! && !(bool)differ.Invoke(null, [filled, filled])!, $"{typeof(T)}");
            Assert.IsTrue((bool)differ.Invoke(null, [filled, default(T)])! && !(bool)equal.Invoke(null, [filled, default(T)])!, $"{typeof(T)}");
        }
    }

    private static void CompareProperties<T>(T filled) where T : struct
    {
        foreach (var property in GetPropertiesToSet(typeof(T)))
        {
            object changed = default(T), other = filled;
            property.SetValue(changed, property.GetValue(filled));
            property.SetValue(other, property.GetValue(default(T)));
            Assert.AreNotEqual(property.GetValue(default(T)), property.GetValue(filled), $"The list needs another {property.Name} for {typeof(T)}.");
            Assert.AreNotEqual(default(T), (T)changed, $"{typeof(T)}.{property.Name}");
            Assert.AreNotEqual(filled, (T)other, $"{typeof(T)}.{property.Name}");
        }
    }

    private static void CompareConstructors<T>(T filled) where T : struct
    {
        var properties = GetPropertiesToSet(typeof(T)).ToArray();
        foreach (var constructor in typeof(T).GetConstructors().Where(_ => properties.Length > 0))
        {
            var parameters = constructor.GetParameters();
            var value = constructor.Invoke(Array.ConvertAll(parameters, static parameter => CreateArgument(parameter.ParameterType)));
            foreach (var property in properties.Where(property => !parameters.Any(parameter => parameter.Name!.Equals(property.Name, StringComparison.OrdinalIgnoreCase))))
            {
                Assert.AreEqual(property.GetValue(default(T)), property.GetValue(value), $"{typeof(T)}.{property.Name} after {constructor}");
            }
        }
    }

    // A constructor may refuse null for these.
    private static object? CreateArgument(Type type)
        => type == typeof(GeometryPath) ? GeometryPath.Empty
            : type == typeof(PathBuilder) ? new PathBuilder()
            : type == typeof(TextureView) ? RuntimeHelpers.GetUninitializedObject(typeof(TextureView))
            : type.IsValueType ? RuntimeHelpers.GetUninitializedObject(type) : null;

    private static void CompareDefaults<T>(T filled) where T : struct
    {
        foreach (var property in GetPropertiesToSet(typeof(T)))
        {
            object value = default(T);
            property.SetValue(value, property.GetValue(default(T)));
            Assert.AreEqual(default(T), (T)value, $"{typeof(T)}.{property.Name}");
            Assert.AreEqual(default(T).GetHashCode(), value.GetHashCode(), $"{typeof(T)}.{property.Name}");
        }
    }

    // No default value is stored as a difference: 1 - (1 - 0.1) is not 0.1.
    private static void CompareNumbers<T>(T filled) where T : struct
    {
        foreach (var property in GetPropertiesToSet(typeof(T)).Where(static property => property.PropertyType == typeof(double) || property.PropertyType == typeof(float)))
        {
            double[] numbers = property == typeof(OutputColor).GetProperty(nameof(OutputColor.WhiteLevel))
                ? [1e-20, 0.1, 0.7, 1, 203.1]
                : [0, 1e-20, 0.1, 0.7, 1];
            foreach (var number in numbers)
            {
                object value = default(T);
                var expected = Convert.ChangeType(number, property.PropertyType, CultureInfo.InvariantCulture);
                property.SetValue(value, expected);
                Assert.AreEqual(expected, property.GetValue(value), $"{typeof(T)}.{property.Name}");
            }
        }
    }

    // Reflection cannot read a span, such as the dashes of a stroke.
    private static IEnumerable<PropertyInfo> GetPropertiesToSet(Type type)
        => type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(static property => property.GetSetMethod() is not null && !property.PropertyType.IsByRefLike);

    // A dictionary would never find a value again that differs from itself.
    private static void CompareNaN<T>(T filled) where T : struct
    {
        var value = (T)FillWithNaN(filled);
        var copy = value;
        Assert.IsTrue(EqualityComparer<T>.Default.Equals(value, copy), $"{typeof(T)}");
        Assert.IsTrue(value.Equals((object)copy), $"{typeof(T)}");
        Assert.AreEqual(value.GetHashCode(), copy.GetHashCode(), $"{typeof(T)}");
    }

    // Replaces all floating-point numbers in a value, also the ones in the structs in it.
    private static object FillWithNaN(object value)
    {
        switch (value)
        {
            case float:
                return float.NaN;
            case double:
                return double.NaN;
            case Vector128<float>:
                return Vector128.Create(float.NaN);
            case Vector128<double>:
                return Vector128.Create(double.NaN);
        }
        var type = value.GetType();
        if (type is { IsValueType: true, IsPrimitive: false, IsEnum: false })
        {
            foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
            {
                if (field.GetValue(value) is { } old)
                {
                    field.SetValue(value, FillWithNaN(old));
                }
            }
        }
        return value;
    }

    private static void CheckAllocations<T>(T filled) where T : struct
    {
        if (filled is not IEquatable<T>)
        {
            return;
        }

        // The first round compiles.
        var (before, count) = (0L, 0);
        for (var round = 0; round < 2; round++)
        {
            before = GC.GetAllocatedBytesForCurrentThread();
            count += EqualityComparer<T>.Default.Equals(filled, filled) ? 1 : 0;
            count += EqualityComparer<T>.Default.Equals(filled, default) ? 1 : 0;
            count += EqualityComparer<T>.Default.GetHashCode(filled) == EqualityComparer<T>.Default.GetHashCode(filled) ? 1 : 0;
        }
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before, $"{typeof(T)}");
        Assert.AreEqual(4, count, $"{typeof(T)}");
    }

    // Says all structs that fail, not only the first one.
    private static void ForEach(string method)
    {
        var errors = new List<string>();
        foreach (var value in s_values)
        {
            try
            {
                typeof(PublicStructTests).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Static)!.MakeGenericMethod(value.GetType())
                    .Invoke(null, BindingFlags.DoNotWrapExceptions, null, [value], null);
            }
            catch (Exception e)
            {
                errors.Add($"{value.GetType().Name}: {e.GetType().Name}: {e.Message}");
            }
        }
        Assert.IsEmpty(errors, string.Join(Environment.NewLine, errors));
    }

    private static object[] CreateValues()
    {
        var (color, rect, matrix) = (Colors.Teal, new RectF64(1, 2, 3, 5), new Matrix3x2F64(1, 2, 3, 4, 5, 6));
        var font = new Font(FontFace.Load(TestFonts.GetPath(TestFonts.NotoSans)), 12);
        var style = new TextStyle(font, color) { Decorations = TextDecorations.Underline };
        var layout = new TextLayoutBuilder()
            .Append("ab", style)
            .AppendInlineBox(new SizeF64(4, 5), 3, style)
            .Build();
        var visibleRecorder = new PictureRecorder();
        visibleRecorder.DrawImage(new ImageSlot(new(4, 2)), new RectF64(0, 0, 8, 4));
        var visibleImages = new VisibleImages();
        visibleImages.Update(visibleRecorder, new Rect32(0, 0, 20, 20));
        using var shaper = new TextShaper();
        var breakOptions = new LineBreakOptions { Strictness = LineBreakStrictness.Strict, WordBreak = WordBreakMode.KeepAll, Language = "ja", Segmenter = new NoWords() };
        var colors = new ColorMatrix(new(1, 2, 3, 4), new(5, 6, 7, 8), new(9, 10, 11, 12), new(13, 14, 15, 16), new(17, 18, 19, 20));
        using var surface = new BitmapRenderer().CreateSurface(new Size32(1, 1));
        var view = (TextureView)RuntimeHelpers.GetUninitializedObject(typeof(TextureView)); // Without a device, because it is only compared
        return
        [
            // XenoAtom.Drawing.Primitives
            color,
            new ColorComponents(ColorSpace.Oklch, 0.5, null, 0.25, 0.75),
            new ColorRgba8(1, 2, 3, 4),
            new GlyphColor(color),
            new GlyphColorStop(0.5, new GlyphColor(color)),
            new GlyphRotation(1),
            new InsetsF64(1, 2, 3, 4),
            new Matrix3x2F32(1, 2, 3, 4, 5, 6),
            matrix,
            new MatrixPartsF64(new(1, 2), 3, 4, new(5, 6)),
            new Matrix4x4F64(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16),
            new Point32(1, 2),
            new PointF32(1, 2),
            new PointF64(1, 2),
            new Rect32(1, 2, 3, 5),
            new RectF32(1, 2, 3, 5),
            rect,
            new RoundedRectF64(rect, 1),
            new Size32(1, 2),
            new SizeF32(1, 2),
            new SizeF64(1, 2),
            new Stroke(2) { Join = LineJoin.Round, MiterLimit = 3, Cap = LineCap.Round, Dashes = [1, 2], DashOffset = 1 },
            new TextRange(1, 3),

            // XenoAtom.Drawing
            new Backdrop { Blur = 2, BlurQuality = BlurQuality.Fast, ColorMatrix = colors },
            new CacheBudgets { Images = 100, Shapes = 200, Layers = 300 },
            new CacheStatistics { Bytes = 100, Entries = 2, Evicted = 3 },
            new RenderStatistics
            {
                FrameNumber = 1, DrawCalls = 2, Layers = 3, Clips = 4, Area = new Rect32(1, 2, 3, 4), TargetSize = new(5, 6), NewGlyphs = 7, ReusedGlyphs = 8, NewShapes = 9, ReusedShapes = 10,
                ImageCache = new() { Bytes = 1 }, ShapeCache = new() { Entries = 2 }, LayerCache = new() { Evicted = 3 },
            },
            new GpuFrameTime(1, TimeSpan.FromMilliseconds(2)),
            new BitmapDecodeResult { Available = new(1, 2, 3, 5), Changed = new(1, 3, 3, 5), IsFinal = true },
            new BitmapFrameInfo { Duration = TimeSpan.FromSeconds(1), IsComplete = true, NeedsEarlierFrames = true },
            new ClipShape(new PathBuilder().AddRect(rect).Build()) { FillRule = FillRule.EvenOdd, Transform = matrix },
            ColorCurve.CreatePower(2, 3, 4),
            colors,
            new FilterChange(new BlurFilter(2), 3),
            new GainMapChannel { MinStops = 0.5, MaxStops = 2.5, Gamma = 1.5, BaseOffset = 0.01, AlternateOffset = 0.02 },
            new GainMapMetadata
            {
                Red = new() { MinStops = 0.1, MaxStops = 2.0, Gamma = 1.0, BaseOffset = 0.01, AlternateOffset = 0.02 },
                Green = new() { MinStops = 0.2, MaxStops = 2.5, Gamma = 1.1, BaseOffset = 0.02, AlternateOffset = 0.03 },
                Blue = new() { MinStops = 0.3, MaxStops = 3.0, Gamma = 1.2, BaseOffset = 0.03, AlternateOffset = 0.04 },
                BaseHeadroom = 1.5,
                AlternateHeadroom = 4.0,
                Primaries = ColorPrimaries.DisplayP3,
            },
            new GlyphOptions { IsGray = true, IsExact = true },
            new GradientStop(0.5, new ColorComponents(ColorSpace.Hsl, 120, 0.5, 0.25)) { MiddleOffset = 0.75 },
            new ImageOptions { Source = rect, NineSliceCenter = rect, NineSlicePixelsPerUnit = 2, Filter = ImageFilter.Nearest, Opacity = 0.5, ReadsBesideSource = true, TintColor = color, MaxHeadroom = 2 },
            new LayerOptions { Opacity = 0.5, BlendMode = BlendMode.Multiply, BlendSpace = BlendSpace.EncodedSrgb, IsSeamless = true, IsCutOnce = true, IsOpenToBackdrops = true, Blur = 2, BlurQuality = BlurQuality.Fast, ColorMatrix = colors, IsLuminanceMask = true, TintColor = color, Filter = LayerFilter.Source,
                BackdropFilter = new BlurFilter(2), BackdropArea = rect },
            LightSource.CreateSpot(new(1, 2), 3, new(4, 5), 6, 7, 8),
            new OutputColor { Primaries = ColorPrimaries.DisplayP3, Curve = OutputCurve.Pq, WhiteLevel = 100, Headroom = 4 },
            new Paint(color),
            new PlaneOptions { IsBackHidden = true, Scale = 2 },
            PixelArea.Empty.Union(new Rect32(1, 2, 3, 5)).Union(new Rect32(1000, 1000, 1010, 1010)),
            new PictureRecorder().Clip(rect),
            new RenderOptions
            {
                Transform = matrix, Background = color, Area = new Rect32(1, 2, 3, 5), BlendSpace = BlendSpace.EncodedSrgb,
                Output = new OutputColor { Primaries = ColorPrimaries.DisplayP3, Curve = OutputCurve.Pq, WhiteLevel = 100, Headroom = 4 },
                TextWeightCorrection = 0.5, IsSmallTextFitted = false, SubpixelOrder = SubpixelOrder.Rgb, BlurQuality = BlurQuality.Fast, IsPrecise = true, History = new(), ContinuesTarget = true,
            },
            new RenderResult { OmittedBy = RenderLimitKinds.Shapes, ReducedBy = RenderLimitKinds.Paths },
            surface.BeginRead(new(0, 0, 1, 1), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight),
            new SurfaceOptions { BlendSpace = BlendSpace.EncodedSrgb, IsOpaque = true, IsFloat16 = true },
            new Shadow { Color = color, Offset = new(1, 2), Blur = 3, Spread = 4, IsInner = true },
            new VideoFormat { Matrix = VideoMatrix.Bt2020, Subsampling = ChromaSubsampling.Chroma444, ChromaPosition = ChromaPosition.Center, IsFullRange = true, BitDepth = 10, UsesUpperBits = true, Profile = ColorProfile.DisplayP3, PeakLuminance = 1000 },
            visibleImages.Items[0],

            // XenoAtom.Drawing.Text
            new FontFeature("tnum", 2),
            font.Metrics,
            new FontOptions
            {
                Variations = [new("wght", 650)], Features = [new("tnum")], Palette = 1, PaletteColors = [new(1, color)], SyntheticBoldEm = 0.1, SyntheticSlantDegrees = 14,
                AscentOverrideEm = 1, DescentOverrideEm = 0, LineGapOverrideEm = 2,
            },
            new FontPaletteColor(1, color),
            FontStyle.CreateOblique(FontWeight.Bold, -10, 75),
            new FontStyleRange(FontStyle.CreateOblique(FontWeight.Bold, -10, 75), new FontStyle(FontWeight.Black, FontSlant.Italic)),
            new FontVariation("wght", 700),
            font.VerticalMetrics,
            new OpenTypeTag("wght"),
            layout.InlineBoxes[0],
            breakOptions,
            new LineBreakPart(new TextRange(1, 3), breakOptions),
            shaper.Shape("office", new TextRange(1, 5), font, default),
            new ShapingOptions { Direction = TextDirection.RightToLeft, Script = UnicodeScript.Latin, Language = "sr", IsVertical = true },
            layout.Decorations[0],
            new TextFeature(new FontFeature("tnum", 2), new TextRange(1, 3)),
            layout.HitTest(new PointF64(1, 1)),
            layout.Lines[0],
            new TextPosition(1) { IsAfterPrevious = true },
            layout.Runs[0],

            // XenoAtom.Drawing.Vulkan
            new VideoTextures(view, view, view) { Alpha = view },
        ];
    }

    private sealed class NoWords : IWordSegmenter
    {
        public bool TryFindWords(ReadOnlySpan<char> text, UnicodeScript script, string? language, Span<bool> isWordStart) => false;
    }
}
