using System.Numerics;
using System.Runtime.InteropServices;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>
/// Tests that a picture with a limit leaves room for what comes after it, also if it uses up everything that a frame can have of something: a page cannot take the
/// toolbar of the browser with it.
/// </summary>
[TestClass]
[TestCategory("Part5")]
public sealed class PictureReserveTests
{
    private const int Width = 160, Height = 120;
    private const int TopOfToolbar = 70;

    // The page may cost whatever it wants. So something else than its limit ends it.
    private const long Limit = 1L << 60;

    private static readonly Size32 s_size = new(Width, Height);
    private static readonly RectF64 s_page = new(0, 0, Width, TopOfToolbar);
    private static readonly PlaneOptions s_large = new() { Scale = 6 }; // Few planes have as many pixels as a frame can have
    private static readonly Color s_glass = Color.FromSrgb(200, 40, 40, 20);

    // One page draws them too, 64 pixels higher. A renderer then has them once for both.
    private static readonly GeometryPath s_star = CreateStar(GetButton(2), 7, 0);
    private static readonly GeometryPath s_starOfClip = CreateStar(GetButton(6), 5, 1);
    private static readonly GlyphRun s_text = GlyphRenderingTests.CreateRun(TestFonts.NotoSans, "Ok", 12);

    public TestContext TestContext { get; set; } = null!;

    public static IEnumerable<object[]> Pages => CreatePages().Keys.Select(static name => new object[] { name });

    // Each of these pages has more of something than a frame can have, with the small limits of the test.
    private static Dictionary<string, Action<PictureRecorder>> CreatePages() => new()
    {
        ["hidden commands"] = static recorder =>
        {
            // All copies of the inner picture can be seen, and hardly any of its commands.
            var inner = Record(static recorder => Repeat(recorder, 1000, static (recorder, i) => recorder.FillRect(i == 0 ? s_page : new(-50, 0, -40, 10), s_glass)));
            Repeat(recorder, 4300, (recorder, _) => recorder.Draw(inner));
        },
        ["hidden glyphs"] = static recorder =>
        {
            var (glyphs, places) = (new uint[65536], new PointF64[65536]);
            var letter = GlyphRenderingTests.CreateRun(TestFonts.NotoSans, "a", 12);
            Array.Fill(glyphs, letter.Glyphs[0]);
            Array.Fill(places, new PointF64(-1000, 20));
            places[0] = new(20, 20);
            var run = new GlyphRun(letter.Source, 12, glyphs, places);
            Repeat(recorder, 70, (recorder, _) => recorder.DrawGlyphs(run, s_glass));
        },
        ["rectangles"] = static recorder => Repeat(recorder, 20_000, static (recorder, i) => recorder.FillRect(GetPlace(i), s_glass)),
        ["ellipses"] = static recorder => Repeat(recorder, 20_000, static (recorder, i) => recorder.FillEllipse(GetPlace(i), s_glass)),
        ["gradients"] = static recorder => Repeat(recorder, 20_000, static (recorder, i) => recorder.FillRect(GetPlace(i), CreateGradient(2, i))),
        ["stops"] = static recorder => Repeat(recorder, 300, static (recorder, i) => recorder.FillRect(GetPlace(i), CreateGradient(100, i))),
        ["shadows"] = static recorder => Repeat(recorder, 20_000, static (recorder, i) => recorder.DrawShadow(new RoundedRectF64(GetPlace(i), 1), new Shadow { Blur = 2, Color = s_glass })),
        ["paths"] = static recorder => Repeat(recorder, 3000, static (recorder, i) => recorder.Fill(CreateStar(GetPlace(i), 20, i), s_glass)),
        ["paths in pictures"] = static recorder =>
        {
            // Each picture in the page has a limit of its own, and all of them together leave the same room as the page alone.
            var small = Record(static recorder => recorder.FillRect(new(0, 0, 2, 2), s_glass));
            Repeat(recorder, 5, (recorder, _) => recorder.Draw(small, 100_000, Matrix3x2F64.Identity));
            recorder.Draw(Record(CreatePages()["paths"]), Limit, Matrix3x2F64.Identity);
        },
        ["the paths of the toolbar"] = static recorder =>
        {
            Repeat(recorder, 3000, static (recorder, i) => recorder.Fill(CreateStar(GetPlace(i), 20, i), s_glass));
            recorder.Fill(s_star, s_glass, Matrix3x2F64.CreateTranslation(0, -64));
            recorder.Clip(s_starOfClip, Matrix3x2F64.CreateTranslation(0, -64)).Dispose();
            recorder.DrawGlyphs(s_text, s_glass, Matrix3x2F64.CreateTranslation(4, 24));
        },
        ["long path"] = static recorder => recorder.Fill(CreateStar(new(10, 5, 60, 55), 40_000, 1), FillRule.EvenOdd, s_glass),
        ["clips"] = static recorder => Repeat(recorder, 20_000, static (recorder, i) =>
        {
            using (recorder.Clip(new RoundedRectF64(GetPlace(i), 1)))
            {
                recorder.FillRect(s_page, s_glass);
            }
        }),
        ["clips by paths"] = static recorder => Repeat(recorder, 3000, static (recorder, i) =>
        {
            using (recorder.Clip(CreateStar(GetPlace(i), 20, i)))
            {
                recorder.FillRect(s_page, s_glass);
            }
        }),
        ["layers"] = static recorder => Repeat(recorder, 8000, static (recorder, i) => DrawLayer(recorder, new() { Opacity = 0.1 })),
        ["modes"] = static recorder => Repeat(recorder, 8000, static (recorder, i) => DrawLayer(recorder, new() { Opacity = 0.1, BlendMode = BlendMode.Multiply })),
        ["blurs"] = static recorder => Repeat(recorder, 3000, static (recorder, i) => DrawLayer(recorder, new() { Opacity = 0.1, Blur = 3 })),
        // They end where a cell of 16 pixels does. Without a GPU, each one paints again what the ones below it do not hide.
        ["backdrops"] = static recorder => Repeat(recorder, 1200, static (recorder, i) => recorder.DrawBackdrop(new RectF64(0, 0, Width, 64), new Backdrop { Blur = 3 })),
        ["planes"] = static recorder => Repeat(recorder, 100, static (recorder, i) => DrawPlane(recorder, s_page, i, s_large)),
        ["spaces"] = static recorder => Repeat(recorder, 50, static (recorder, i) =>
        {
            using var space = recorder.Space();
            DrawPlane(recorder, s_page, 1, s_large);
            DrawPlane(recorder, s_page, 2, s_large);
        }),
        ["images in parts"] = static recorder =>
        {
            var image = CreateImage(30);
            Repeat(recorder, 3000, (recorder, i) => recorder.DrawImage(image, GetPlace(i), new ImageOptions { NineSliceCenter = new RectF64(10, 10, 20, 20) }));
        },
        ["tints"] = static recorder =>
        {
            var image = CreateImage(10);
            Repeat(recorder, 20_000, (recorder, i) => recorder.DrawImage(image, GetPlace(i), new ImageOptions { TintColor = Color.FromSrgb((byte)i, (byte)(i >> 8), 0, 50) }));
        },
    };

    [TestMethod]
    [DynamicData(nameof(Pages))]
    public void WhatComesAfterAPicture_HasRoom(string name)
    {
        var page = Record(CreatePages()[name]);
        foreach (var kind in (PainterKind[])[PainterKind.Gpu, PainterKind.Cpu])
        {
            using var target = kind == PainterKind.Gpu ? new GpuTarget(Width, Height) : null;
            using var renderer = kind == PainterKind.Gpu ? new VulkanRenderer(GpuTarget.Device, EdgeStore.DefaultMinCapacity, AtlasStore.DefaultMinCapacity, maxBufferSize: 1 << 18) { MaxLayerPixels = 1 << 25 } : null;
            renderer?.Layers.MaxInterrupts = 1024;
            var expected = Draw(DrawToolbar, out var result);
            Assert.AreEqual(default, result, $"{kind}");
            foreach (var place in (Place[])[Place.Alone, Place.AfterAnother, Place.InPicture, Place.InLayer, .. name == "paths" ? (Place[])[Place.AfterMany] : []])
            {
                var actual = Draw(recorder =>
                {
                    DrawPage(recorder, page, place);
                    DrawToolbar(recorder);
                }, out result);
                TestContext.WriteLine($"{kind}, {place}: {result}");
                Assert.AreEqual(RenderLimitKinds.None, result.OmittedBy & RenderLimitKinds.Work, $"{kind}, {place}");
                var (difference, where) = GetDifference(expected, actual);
                Assert.IsLessThan(0.02f, difference, $"{kind}, {place} at {where}: {result}");
            }

            Vector4[] Draw(Action<PictureRecorder> draw, out RenderResult result)
            {
                var (recorder, options, drawn) = (new PictureRecorder(), new RenderOptions { Background = Colors.White }, default(RenderResult));
                draw(recorder);
                if (renderer is not null)
                {
                    var values = target!.Draw<Vector4>(commands => drawn = renderer.Render(commands, target.Framebuffer, recorder, options));
                    result = drawn;
                    return values;
                }
                var pixels = new Half[Width * Height * 4];
                var limits = CellLimits.Default with { Items = 4000, Clips = 4000, Edges = 40_000, GlyphBytes = 1 << 16, Divisions = 4 };
                result = new BitmapRenderer(limits).Render(
                    new BitmapSpan(s_size, BitmapFormat.RgbaF16Linear, BitmapAlpha.PremultipliedLinear, MemoryMarshal.AsBytes(pixels.AsSpan()), Width * 8), recorder, options);
                return [.. Enumerable.Range(0, Width * Height).Select(i => new Vector4((float)pixels[i * 4], (float)pixels[i * 4 + 1], (float)pixels[i * 4 + 2], (float)pixels[i * 4 + 3]))];
            }
        }
    }

    [TestMethod]
    [DataRow("edges", false)]
    [DataRow("edges", true)]
    [DataRow("stops", false)]
    [DataRow("stops", true)]
    [DataRow("glyphs", false)]
    [DataRow("glyphs", true)]
    [DataRow("blurs", false)]
    [DataRow("blurs", true)]
    [DataRow("backdrops", false)]
    [DataRow("backdrops", true)]
    [DataRow("rows", false)]
    [DataRow("rows", true)]
    [DataRow("rows of layers", false)]
    [DataRow("rows of layers", true)]
    [DataRow("rows below backdrops", false)]
    [DataRow("rows below backdrops", true)]
    public void WhatComesAfterAPictureInTheSameCell_HasRoom(string name, bool isOverWhite)
    {
        // White hides all that is below it, so a renderer without a GPU forgets that. It still knows what the picture has to leave.
        var triangle = new PathBuilder().AddPolygon([new(1, 1), new(1, 7), new(7, 7)]).Build();
        var limits = name switch
        {
            "edges" => CellLimits.Default with { Edges = 128 },
            "stops" => CellLimits.Default with { Items = 64 },
            "blurs" or "backdrops" => CellLimits.Default with { SurfacePixels = 1 << 17 }, // Each picture counts for 4096 pixels
            "rows" or "rows of layers" or "rows below backdrops" => CellLimits.Default with { RowItems = 64 },
            _ => CellLimits.Default with { GlyphBytes = 1024 },
        };
        var page = Record(recorder =>
        {
            recorder.FillRect(new(0, 0, isOverWhite ? 16 : 8, 16), isOverWhite ? Colors.White : s_glass);
            Repeat(recorder, 200, (recorder, i) =>
            {
                switch (name)
                {
                    case "edges":
                        recorder.Fill(triangle, s_glass);
                        break;
                    case "stops":
                        recorder.FillRect(new(2, 2, 6, 6), CreateGradient(i < 50 ? 20 : 2, i)); // The short ones take the last places
                        break;
                    case "blurs":
                        using (recorder.Layer(new LayerOptions { Blur = 0.5 }))
                        {
                            recorder.FillRect(new(2, 2, 5, 5), s_glass);
                        }
                        break;
                    case "rows":
                        recorder.FillRect(new(2, 2, 6, 6), s_glass);
                        break;
                    case "rows of layers":
                        using (recorder.Layer(0.5))
                        {
                            recorder.FillRect(new(2, 2, 5, 5), s_glass);
                            recorder.FillRect(new(3, 3, 6, 6), s_glass);
                        }
                        break;
                    case "backdrops" or "rows below backdrops":
                        recorder.DrawBackdrop(new RectF64(1, 1, 6, 6), new Backdrop { Blur = 0.5 });
                        break;
                    default:
                        recorder.DrawGlyphs(GlyphRenderingTests.CreateRun(TestFonts.NotoSans, "a", 8 + i * 0.01), s_glass, Matrix3x2F64.CreateTranslation(1, 8));
                        break;
                }
            });
        });
        var expected = Draw(isWithPage: false, out _);
        var actual = Draw(isWithPage: true, out var result);
        TestContext.WriteLine($"{result}");
        CollectionAssert.AreEqual(expected, actual);

        byte[] Draw(bool isWithPage, out RenderResult result)
        {
            var target = new WritableBitmap(new(16, 16), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
            result = new BitmapRenderer(limits).Render(target, Record(recorder =>
            {
                if (isWithPage)
                {
                    using var clip = recorder.Clip(new RectF64(0, 0, 16, 16)); // It hides nothing
                    recorder.Draw(page, Limit, Matrix3x2F64.Identity);
                }
                else if (isOverWhite)
                {
                    recorder.FillRect(new(0, 0, 16, 16), Colors.White);
                }
                recorder.Fill(new PathBuilder().AddPolygon([new(8, 16), new(16, 8), new(16, 16)]).Build(), Colors.Blue);
                recorder.FillRect(new(9, 1, 15, 7), CreateGradient(20, 1000));
                using (recorder.Layer(new LayerOptions { Blur = 0.5 }))
                {
                    recorder.FillRect(new(11, 9, 14, 11), Colors.Red);
                }
                recorder.DrawBackdrop(new RectF64(12, 5, 15, 14), new Backdrop { Blur = 0.5 });
            }), new RenderOptions { Background = Colors.White });
            return [.. Enumerable.Range(0, 16).SelectMany(y => target.ToBitmap().Pixels.Slice(y * 64 + 36, 28).ToArray())]; // Right of the page
        }
    }

    private enum Place
    {
        Alone,
        AfterAnother,
        AfterMany,
        InPicture,
        InLayer,
    }

    private static void DrawPage(PictureRecorder recorder, Picture page, Place place)
    {
        using var clip = recorder.Clip(s_page);
        switch (place)
        {
            case Place.Alone:
                recorder.Draw(page, Limit, Matrix3x2F64.Identity);
                break;
            case Place.AfterAnother:
                recorder.Draw(page, Limit, Matrix3x2F64.Identity);
                recorder.Draw(page, Limit, Matrix3x2F64.CreateTranslation(1, 0));
                break;
            case Place.AfterMany:
                var small = Record(static recorder => recorder.FillRect(new(0, 0, 2, 2), s_glass));
                Repeat(recorder, 20, (recorder, _) => recorder.Draw(small, 100_000, Matrix3x2F64.Identity));
                recorder.Draw(page, Limit, Matrix3x2F64.Identity);
                break;
            case Place.InPicture:
                recorder.Draw(Record(recorder => recorder.Draw(page, Limit, Matrix3x2F64.Identity)));
                break;
            default:
                using (recorder.Layer(0.5))
                {
                    recorder.Draw(page, Limit, Matrix3x2F64.Identity);
                    recorder.FillRect(s_page, s_glass);
                }
                break;
        }
    }

    private static void DrawToolbar(PictureRecorder recorder)
    {
        recorder.FillRect(new(0, TopOfToolbar, Width, Height), Colors.White);
        recorder.DrawGlyphs(s_text, Colors.Black, Matrix3x2F64.CreateTranslation(4, 88));
        recorder.FillRoundedRect(new RoundedRectF64(GetButton(1), 4), CreateGradient(3, 1000));
        recorder.Fill(s_star, Colors.Green);
        recorder.DrawShadow(new RoundedRectF64(GetButton(3).Inflate(-4), 2), new Shadow { Blur = 3, Color = Colors.Black });
        using (recorder.Layer(0.5))
        {
            recorder.FillEllipse(GetButton(4), Colors.Red);
            recorder.FillRect(GetButton(4).Inflate(-4), Colors.Blue);
        }
        using (recorder.Layer(new LayerOptions { Blur = 2 }))
        {
            recorder.FillRect(GetButton(5).Inflate(-5), Colors.Blue);
        }
        using (recorder.Clip(s_starOfClip))
        {
            recorder.FillRect(GetButton(6), Colors.Purple);
        }
        using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.Multiply }))
        {
            recorder.FillRect(GetButton(7), Colors.Orange);
            recorder.FillEllipse(GetButton(7), Colors.Teal);
        }
        recorder.DrawImage(CreateImage(8), GetButton(8));
        DrawPlane(recorder, GetButton(9), 1, default);
        recorder.FillRect(GetButton(10), Colors.Navy);
        recorder.DrawBackdrop(new RoundedRectF64(GetButton(10).Inflate(-4), 2), new Backdrop { Blur = 1 });
        var icon = new PictureImage(Record(static recorder => recorder.FillEllipse(new(0, 0, 16, 16), Colors.Brown)), new(0, 0, 16, 16), new(16, 16));
        recorder.DrawImage(icon, GetButton(11));
    }

    private static RectF64 GetButton(int index) => RectF64.FromSize(4 + index % 7 * 22, TopOfToolbar + 4 + index / 7 * 24, 18, 18);

    private static (float Difference, Point32 Where) GetDifference(Vector4[] expected, Vector4[] actual)
    {
        var (largest, where) = (0f, default(Point32));
        for (var i = TopOfToolbar * Width; i < expected.Length; i++)
        {
            var difference = Vector4.Abs(expected[i] - actual[i]);
            var most = Math.Max(Math.Max(difference.X, difference.Y), Math.Max(difference.Z, difference.W));
            (largest, where) = most > largest ? (most, new(i % Width, i / Width)) : (largest, where);
        }
        return (largest, where);
    }

    private static void DrawLayer(PictureRecorder recorder, LayerOptions options)
    {
        using var layer = recorder.Layer(options);
        recorder.FillRect(s_page, s_glass);
        recorder.FillEllipse(s_page, s_glass);
    }

    private static void DrawPlane(PictureRecorder recorder, RectF64 rect, int index, PlaneOptions options)
    {
        var middle = rect.Center;
        var matrix = Matrix4x4F64.CreateTranslation(-middle.X, -middle.Y, 0) * Matrix4x4F64.CreateRotationY(0.3 + index % 7 * 0.05)
            * Matrix4x4F64.CreatePerspective(400) * Matrix4x4F64.CreateTranslation(middle.X, middle.Y, 0);
        using var plane = recorder.Plane(matrix, options);
        recorder.FillRect(rect, Color.FromSrgb(20, 90, 200, 200));
    }

    private static RectF64 GetPlace(int index) => RectF64.FromSize(2 + index * 7 % 140, 2 + index * 3 % 50, 9.5, 9.5);

    private static LinearGradient CreateGradient(int count, int seed) => new(new(0, 0), new(Width, 0),
        [.. Enumerable.Range(0, count).Select(i => new GradientStop((double)i / (count - 1), Color.FromSrgb((byte)(seed + i * 90), (byte)(seed >> 8), (byte)(i * 120))))]);

    private static Bitmap CreateImage(int size) => Bitmap.Create(new(size, size), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, 0, static (span, _) =>
    {
        for (var i = 0; i < span.Length; i++)
        {
            span[i] = (byte)(i * 37);
        }
    });

    private static GeometryPath CreateStar(RectF64 rect, int count, int seed)
    {
        var builder = new PathBuilder();
        for (var i = 0; i < count; i++)
        {
            var (angle, length) = (seed * 0.01 + i * 2 * Math.PI / count, (i & 1) == 0 ? 0.5 : 0.25);
            var place = rect.Center + new SizeF64(Math.Cos(angle) * length * rect.Width, Math.Sin(angle) * length * rect.Height);
            if (i == 0)
            {
                builder.MoveTo(place);
            }
            else
            {
                builder.LineTo(place);
            }
        }
        return builder.Close().Build();
    }

    private static void Repeat(PictureRecorder recorder, int count, Action<PictureRecorder, int> draw)
    {
        for (var i = 0; i < count; i++)
        {
            draw(recorder, i);
        }
    }

    private static Picture Record(Action<PictureRecorder> draw)
    {
        var recorder = new PictureRecorder();
        draw(recorder);
        return recorder.Finish();
    }
}
