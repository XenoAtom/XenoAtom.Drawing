using System.Numerics;
using System.Runtime.CompilerServices;
using XenoAtom.Drawing.Testing;
using static XenoAtom.Drawing.Testing.InventedFont;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Draws glyphs that have colors of their own, such as emoji.</summary>
[TestClass]
[TestCategory("Part1")]
public sealed class ColorGlyphTests
{
    private const int Width = 160;
    private const int Height = 120;

    private static readonly Rect32 s_view = new(0, 0, Width, Height);
    private static readonly RenderOptions s_exact = new() { TextWeightCorrection = 0, IsSmallTextFitted = false };

    private static readonly byte[] s_pixels = CreatePixels(8, 8);

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void Layers_AreExact(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var font = CreateFont();
        var random = new RandomNumbers(5);
        for (var i = 0; i < 24; i++)
        {
            // Small and large ones, and some that are turned.
            var size = i % 3 == 0 ? random.Next(65, 100) : random.Next(10, 64);
            var matrix = (i % 4 == 0 ? Matrix3x2F64.CreateRotation(random.Next(-3, 3)) : Matrix3x2F64.Identity)
                         * Matrix3x2F64.CreateTranslation(random.Next(30, Width - 30), random.Next(40, Height - 20));
            var run = new GlyphRun(font, size, [1, 10, 10], [new(-size * 0.4, 0), new(0, 0), new(size * 0.7, 3.3)], i % 4 == 1 ? [new(0.3), new(-2), new(Math.PI / 2)] : []);
            var color = Color.FromLinear(0.1f, 0.6f, 0.9f, i % 5 == 0 ? 0.4f : 1);
            var recorder = new PictureRecorder();
            recorder.DrawGlyphs(run, color, matrix);
            var expected = DrawReference(run, color, matrix);
            for (var frame = 0; frame < 2; frame++)
            {
                var pixels = painter.Draw(recorder, s_exact);
                CheckPixels(expected, pixels, 0.012, $"Run {i}, frame {frame}");
            }
        }
    }

    // The gradients of a font change in linear light in every frame, and what they draw is blended as the frame does it.
    [TestMethod]
    [DataRow(PainterKind.Gpu, BlendSpace.Linear)]
    [DataRow(PainterKind.Gpu, BlendSpace.EncodedSrgb)]
    public void Graphs_AreExact(PainterKind kind, BlendSpace blendSpace)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var graphs = new RandomGraphs(9);
        for (var i = 0; i < 150; i++)
        {
            var hasOutlineInOutline = i % 3 == 0;
            var graph = new Layers(graphs.CreateShape(hasOutlineInOutline), graphs.CreateShape(hasOutlineInOutline), graphs.CreateShape());
            CheckGraph(painter, graphs.Random, graph, i, hasOutlineInOutline, blendSpace);
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu, BlendSpace.Linear)]
    [DataRow(PainterKind.Cpu, BlendSpace.Linear)]
    [DataRow(PainterKind.Gpu, BlendSpace.EncodedSrgb)]
    [DataRow(PainterKind.Cpu, BlendSpace.EncodedSrgb)]
    public void Groups_AreExact(PainterKind kind, BlendSpace blendSpace)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var graphs = new RandomGraphs(11);
        var modes = Enum.GetValues<BlendMode>();
        for (var i = 0; i < modes.Length * 6; i++)
        {
            // Below and above the group, the painting has other shapes, which the mode must not see. Two shapes overlap at the edge of the outline
            // around the group: if it cut each one for itself, there would be too much of them.
            var (mode, groupKind) = (modes[i % modes.Length], i / modes.Length % 3);
            InventedFont.Paint group = new Composite(graphs.CreateShape(), mode, new Layers(graphs.CreateShape(), graphs.CreateShape()));
            group = groupKind switch
            {
                0 => group,
                1 => new Shape(1, group),
                _ => new Shape(1, new Composite(group, modes[graphs.Random.NextInt(modes.Length)], new Layers(graphs.CreateShape(), graphs.CreatePaint()))),
            };
            CheckGraph(painter, graphs.Random, new Layers(graphs.CreateShape(), group, graphs.CreateShape()), i, hasSamples: false, blendSpace);
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu, 1f)]
    [DataRow(PainterKind.Cpu, 1f)]
    [DataRow(PainterKind.Gpu, 0.4f)]
    [DataRow(PainterKind.Cpu, 0.4f)]
    public void AMode_DoesNotSeeWhatIsBelowTheGlyph(PainterKind kind, float alpha)
    {
        // This font has no group around its modes, and the second glyph lies on the first one.
        using var painter = new TestPainter(kind, Width, Height);
        var color = Colors.Red.WithAlpha(alpha);
        foreach (var mode in Enum.GetValues<BlendMode>())
        {
            foreach (var blendSpace in Enum.GetValues<BlendSpace>())
            {
                var run = new GlyphRun(new FontWithoutGroups(mode), 60, [0, 0], [new(20, 80), new(50, 90)]);
                var recorder = new PictureRecorder();
                recorder.DrawGlyphs(run, color);
                var actual = painter.Draw(recorder, s_exact with { BlendSpace = blendSpace });
                CheckPixels(DrawReference(run, color, Matrix3x2F64.Identity, default, blendSpace), actual, 0.012, $"{mode}, {blendSpace}");
            }
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void HundredsOfModes_AreAllDrawn(bool areBesideEachOther)
    {
        // This mode has to read what is below it. All glyphs share the passes for that, wherever they are.
        using var target = new GpuTarget(Width, Height);
        using var renderer = new VulkanRenderer(GpuTarget.Device);
        const int size = 8, columns = Width / size, count = columns * (Height / size); // 300
        var positions = Enumerable.Range(0, count).Select(i => areBesideEachOther ? new PointF64(i % columns * size, (i / columns + 1) * size) : new(0, size)).ToArray();
        var recorder = new PictureRecorder();
        recorder.DrawGlyphs(new(new FontWithoutGroups(BlendMode.SoftLight), size, new uint[count], positions), Colors.White);
        var pixels = target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, s_exact));
        Assert.AreEqual(4, renderer.Layers.Passes.Length); // The groups, what is below them in their glyphs, both mixed, and the frame

        // Both squares are in this pixel of a glyph.
        var expected = ReferenceBlender.Blend(new Vector4(0.5f), new Vector4(0.9f, 0.5f, 0.1f, 1), BlendMode.SoftLight);
        for (var i = 0; i < (areBesideEachOther ? count : 1); i++)
        {
            var actual = pixels[(i / columns * size + 3) * Width + i % columns * size + 3];
            Assert.IsLessThan(1 / 255.0, GetError(expected, actual), $"Glyph {i}: {actual} instead of {expected}");
        }
    }

    // Draws a graph at a random place, and compares it with the reference.
    private static void CheckGraph(TestPainter painter, RandomNumbers random, InventedFont.Paint graph, int i, bool hasSamples, BlendSpace blendSpace)
    {
        var size = i % 2 == 0 ? random.Next(65, 100) : random.Next(20, 64);
        var run = new GlyphRun(CreateFont().Add(12, graph), size, [12], [new(0, 0)]);
        var matrix = Matrix3x2F64.CreateTranslation(random.Next(10, Width - 90), random.Next(90, Height - 10));
        var color = Color.FromLinear(0.1f, 0.6f, 0.9f, i % 5 == 0 ? 0.4f : 1);
        var recorder = new PictureRecorder();
        recorder.DrawGlyphs(run, color, matrix);
        var actual = painter.Draw(recorder, s_exact with { BlendSpace = blendSpace });

        // Where a color changes at once, a pixel can be on the other side. So the colors of the places beside it are right too. The same for the modes that
        // jump from one color to the next: black over a color burns it completely, except the largest number.
        var (min, max) = (new Vector4[Width * Height], new Vector4[Width * Height]);
        Array.Fill(min, Vector4.One);
        var runOfNextColors = new GlyphRun(CreateFont(1e-5f).Add(12, graph), size, [12], [new(0, 0)]);
        foreach (var (x, y, nextRun) in ((double, double, GlyphRun)[])[(0, 0, run), (1, 0, run), (-1, 0, run), (0, 1, run), (0, -1, run), (0, 0, runOfNextColors)])
        {
            var expected = DrawReference(nextRun, color, matrix, new(x / 128, y / 128), blendSpace);
            for (var j = 0; j < expected.Length; j++)
            {
                (min[j], max[j]) = (Vector4.Min(min[j], expected[j]), Vector4.Max(max[j], expected[j]));
            }
        }
        var nearest = actual.Select((pixel, j) => Vector4.Clamp(pixel, min[j], max[j])).ToArray();
        if (!hasSamples)
        {
            CheckPixels(nearest, actual, 0.012, $"Graph {i}, {graph}");
            return;
        }

        // Where two edges cross in one pixel, 16 samples say what is in both. The reference multiplies.
        var wrong = Enumerable.Range(0, actual.Length).Where(j => GetError(nearest[j], actual[j]) > 0.012).ToArray();
        Assert.IsLessThan(80, wrong.Length, $"Graph {i}");
        foreach (var j in wrong)
        {
            Assert.IsLessThan(0.25, GetError(nearest[j], actual[j]), $"Graph {i}, pixel {j % Width}, {j / Width}: {actual[j]} instead of {nearest[j]}");
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu, 1f)]
    [DataRow(PainterKind.Cpu, 1f)]
    [DataRow(PainterKind.Gpu, 0.25f)]
    [DataRow(PainterKind.Cpu, 0.25f)]
    public void Bitmaps_AreImages(PainterKind kind, float alpha)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var font = CreateFont();
        var recorder = new PictureRecorder();

        // On the screen, the glyph starts at 20.25 and stands on 40.
        recorder.DrawGlyphs(new(font, 30, [11], [new(20.3, 40.4)]), Colors.Red.WithAlpha(alpha));
        var actual = painter.Draw(recorder, s_exact);

        recorder.Clear();
        var bitmap = new Bitmap(new(8, 8), BitmapFormat.Bgra8Srgb, BitmapAlpha.PremultipliedLinear, s_pixels);
        recorder.DrawImage(bitmap, new(20.25, 40 - 0.9 * 30, 20.25 + 30, 40 + 0.1 * 30), new() { Opacity = alpha });
        var expected = painter.Draw(recorder, s_exact);
        Assert.IsGreaterThan(alpha / 4, expected.Max(static pixel => pixel.Y));
        CheckPixels(expected, actual, 1 / 255.0, $"Alpha {alpha}");
    }

    // The raw pixels of a font are multiplied by the alpha after encoding, and the ones of a file are not multiplied.
    [TestMethod]
    [DataRow(PainterKind.Gpu, BlendSpace.Linear)]
    [DataRow(PainterKind.Cpu, BlendSpace.Linear)]
    [DataRow(PainterKind.Gpu, BlendSpace.EncodedSrgb)]
    [DataRow(PainterKind.Cpu, BlendSpace.EncodedSrgb)]
    public void BitmapsWithAnAlpha_HaveTheColorsOfTheFont(PainterKind kind, BlendSpace blendSpace)
    {
        using var painter = new TestPainter(kind, Width, Height);
        foreach (var (raw, color) in ((byte[], ColorRgba8)[])[([0, 128, 0, 128], new(0, 255, 0, 128)), ([32, 64, 128, 128], new(255, 128, 64, 128)), ([9, 80, 200, 255], new(200, 80, 9))])
        {
            var file = new Bitmap(new(1, 1), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight, [color.R, color.G, color.B, color.A]).Encode(new PngEncodeOptions());
            foreach (var font in (GlyphSource[])[new OnePixelFont(isFile: false, raw), new OnePixelFont(isFile: true, file)])
            {
                var recorder = new PictureRecorder();
                recorder.DrawGlyphs(new(font, 40, [0], [new(20, 80)]), Colors.Black);
                var actual = painter.Draw(recorder, s_exact with { BlendSpace = blendSpace })[60 * Width + 40];
                var expected = Color.FromSrgb(color.R, color.G, color.B, color.A).ToPremultiplied();
                Assert.IsLessThan(1 / 255.0, GetError(expected, actual), $"{font}, {color}: {actual} instead of {expected}");
            }
        }
    }

    // What an emoji draws can be in a pass of its own, or need the last place for a texture. The letters after it still have the image of the text.
    [TestMethod]
    [DataRow(PainterKind.Gpu, 30, 1f)]
    [DataRow(PainterKind.Cpu, 30, 1f)]
    [DataRow(PainterKind.Gpu, 30, 0.5f)]
    [DataRow(PainterKind.Gpu, 80, 1f)]
    [DataRow(PainterKind.Cpu, 80, 1f)]
    [DataRow(PainterKind.Gpu, 80, 0.5f)]
    public void LettersAfterAnEmoji_HaveTheImageOfTheText(PainterKind kind, double size, float alpha)
    {
        var font = CreateFont();
        var stripes = new byte[300 * 4];
        for (var i = 0; i < stripes.Length; i++)
        {
            stripes[i] = (byte)(i % 4 == 3 || i / 40 % 3 == i % 4 ? 255 : 0);
        }
        var bitmap = new Bitmap(new(300, 1), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, stripes);
        var paint = new Paint(new ImagePattern(bitmap) { TileX = ImageTile.Repeat, TileY = ImageTile.Repeat, Filter = ImageFilter.Nearest }).MultiplyOpacity(alpha);
        foreach (var maxTextures in new[] { 0, 1 })
        {
            using var painter = new TestPainter(kind, Width, Height, maxTextures: maxTextures);
            foreach (var glyphs in (uint[][])[[10, 1], [11, 1], [1, 10, 1], [1, 11, 1], [10, 11, 1, 1, 11, 10, 1]])
            {
                var positions = glyphs.Select((_, i) => new PointF64(5 + i * (Width - size) / glyphs.Length, 85)).ToArray();
                var (recorder, single) = (new PictureRecorder(), new PictureRecorder());
                recorder.DrawGlyphs(new(font, size, glyphs, positions), paint);
                for (var i = 0; i < glyphs.Length; i++)
                {
                    single.DrawGlyphs(new(font, size, [glyphs[i]], [positions[i]]), paint);
                }
                var expected = painter.Draw(single, s_exact);
                for (var frame = 0; frame < 3; frame++)
                {
                    var actual = painter.Draw(recorder, s_exact);
                    CheckPixels(expected, actual, 1 / 255.0, $"{string.Join(", ", glyphs)}, {maxTextures} textures, frame {frame}");
                }
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void TransparentText_IsTransparentEverywhere(PainterKind kind)
    {
        // The three parts of the glyph do not touch. One has the color of the text, and the others have their own, one of them a gradient.
        using var painter = new TestPainter(kind, Width, Height);
        var font = new InventedFont(Colors.Red).Add(1, new PathBuilder().AddRect(new(0, 0, 400, 1000)).Build()).Add(2, new PathBuilder().AddRect(new(600, 0, 1000, 1000)).Build())
            .Add(3, new PathBuilder().AddRect(new(420, 0, 580, 1000)).Build())
            .Add(10, new Layers(new Shape(1, new Solid(0, 1)), new Shape(2, new Solid(TextColor, 0.5f)),
                new Shape(3, new Linear(new(0, 0), new(1000, 0), new(0, 1000), GradientSpread.Pad, (0, 0, 1), (1, 0, 0)))));
        var run = new GlyphRun(font, 50, [10], [new(20, 80)]);
        Paint[] paints = [Color.FromLinear(0, 0, 1, 0.5f), new Paint(new LinearGradient(new(0, 0), new(1, 0), Color.FromLinear(0, 0, 1), Colors.White)).MultiplyOpacity(0.5f)];
        foreach (var paint in paints)
        {
            var recorder = new PictureRecorder();
            recorder.DrawGlyphs(run, paint);
            var pixels = painter.Draw(recorder, s_exact);
            var (own, text, gradient) = (pixels[60 * Width + 30], pixels[60 * Width + 60], pixels[60 * Width + 45]);
            Assert.IsLessThan(0.003f, Vector4.Distance(new(0.5f, 0, 0, 0.5f), own), $"{own}");
            Assert.IsLessThan(0.003f, Vector4.Distance(new(0, 0, 0.25f, 0.25f), text), $"{text}");
            Assert.IsLessThan(0.006f, Vector4.Distance(new(0.245f, 0, 0, 0.245f), gradient), $"{gradient}");
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void WhatCannotBeRecorded_IsAnOutline(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var outline = new PathBuilder().AddEllipse(new(0, 0, 1000, 700)).Build();
        var plain = new InventedFont().Add(1, outline);
        var damaged = new DamagedFont(plain);
        var actual = Draw(damaged);
        Assert.AreEqual(1, actual[50 * Width + 40].W);
        CheckPixels(Draw(plain), actual, 0.001, "Outline"); // The bounds differ, and so do the tiles

        Vector4[] Draw(GlyphSource font)
        {
            var recorder = new PictureRecorder();
            recorder.DrawGlyphs(new(font, 40, [1], [new(20, 65)]), Colors.Green);
            recorder.DrawGlyphs(new(font, 80, [1], [new(70, 100)]), Colors.Green);
            return painter.Draw(recorder, s_exact);
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void Renderer_DoesNotKeepTheFont(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var source = Draw(painter);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Assert.IsFalse(source.IsAlive);
        GC.KeepAlive(painter);

        [MethodImpl(MethodImplOptions.NoInlining)]
        static WeakReference Draw(TestPainter painter)
        {
            var font = CreateFont();
            var recorder = new PictureRecorder();
            recorder.DrawGlyphs(new(font, 20, [10, 11], [new(50, 50), new(80, 50)]), Colors.White);
            for (var frame = 0; frame < 3; frame++)
            {
                painter.Draw(recorder, s_exact);
            }
            return new(font);
        }
    }

    [TestMethod]
    public void Paintings_AreRecordedOnce_AndForgottenWhenTheyAreOld()
    {
        var font = CreateFont();
        var paintings = new GlyphPaintings(maxSize: 1000);
        paintings.BeginFrame();
        Assert.IsNull(paintings.Get(font, 1, Colors.Red), "An outline");
        Assert.IsNull(paintings.Get(font, 99, Colors.Red), "Nothing");
        var layers = paintings.Get(font, 10, Colors.Red);
        var bitmap = paintings.Get(font, 11, Colors.Red);
        Assert.IsNotNull(layers);
        Assert.IsNotNull(bitmap);
        Assert.AreSame(layers, paintings.Get(font, 10, Colors.Red));
        Assert.AreNotSame(layers, paintings.Get(font, 10, Colors.Blue), "A part has the color of the text.");
        Assert.AreSame(bitmap, paintings.Get(font, 11, Colors.Blue));
        Assert.AreSame(bitmap, paintings.Get(font, 11, Colors.Blue.WithAlpha(0.5f)), "The alpha belongs to where it is drawn.");
        Assert.AreSame(layers, paintings.Get(font, 10, Colors.Red.WithAlpha(0.5f)));
        Assert.IsGreaterThan(1000, paintings.Size);

        // All were drawn in the last frame, so they stay.
        paintings.BeginFrame();
        Assert.AreSame(layers, paintings.Get(font, 10, Colors.Red));
        for (var i = 1; i <= 20; i++)
        {
            Assert.IsNotNull(paintings.Get(font, 10, Color.FromLinear(0, 0, i / 32f)));
        }

        // Now the bitmap and the text in many colors are old.
        paintings.BeginFrame();
        var size = paintings.Size;
        Assert.AreSame(layers, paintings.Get(font, 10, Colors.Red));
        paintings.BeginFrame();
        Assert.IsLessThan(size, paintings.Size);
        Assert.AreSame(layers, paintings.Get(font, 10, Colors.Red));
        Assert.AreNotSame(bitmap, paintings.Get(font, 11, Colors.Red));
    }

    [TestMethod]
    public void TextThatFades_RecordsEachGlyphOnce()
    {
        var font = CreateFont();
        var run = new GlyphRun(font, 20, [1, 10, 11, 1, 11], [new(10, 50), new(30, 50), new(60, 50), new(90, 50), new(110, 50)]);
        var recorder = new PictureRecorder();
        var cache = new TileCache(new());
        cache.ResetAtlas(AtlasStore.DefaultMinCapacity);
        var images = new ImageCache(4096);
        var builder = new FrameBuilder(cache, images: images);
        const int frames = 100;
        var framesWithNewTiles = 0;
        for (var frame = 1; frame <= frames / 2; frame++)
        {
            Build(frame);
        }
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var frame = frames / 2 + 1; frame <= frames; frame++)
        {
            Build(frame);
        }
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.AreEqual(3, font.PaintingCount, "The bitmap, and the layers: in black, which finds that a part has the color of the text, and in red");
        Assert.AreEqual(1, images.Count);
        Assert.AreEqual(1, framesWithNewTiles);

        void Build(int frame)
        {
            recorder.Clear();
            recorder.DrawGlyphs(run, Colors.Red.WithAlpha((float)frame / frames));
            cache.BeginFrame();
            builder.Build(recorder.Content, Matrix3x2F64.Identity, s_view, hasDepth: false);
            framesWithNewTiles += cache.NewEdges.IsEmpty ? 0 : 1;
            cache.OnUploaded();
            cache.OnAtlasWritten();
        }
    }

    [TestMethod]
    public void Bitmaps_WithoutAPlaceForTheirPaint_AreLeftOut()
    {
        // The text takes the last of the 16 paints, so only its outline is drawn.
        var recorder = new PictureRecorder();
        var gradient = new LinearGradient(new(0, 0), new(10, 0), Colors.Red, Colors.Blue);
        for (var i = 0; i < 15; i++)
        {
            recorder.FillRect(new(0, 0, 5, 5), gradient);
        }
        recorder.DrawGlyphs(new(CreateFont(), 20, [11, 1, 11], [new(10, 50), new(40, 50), new(70, 50)]), gradient);
        var cache = new TileCache(new());
        cache.ResetAtlas(AtlasStore.DefaultMinCapacity);
        var builder = new FrameBuilder(cache, 1024);
        cache.BeginFrame();
        builder.Build(recorder.Content, Matrix3x2F64.Identity, s_view, hasDepth: false);
        Assert.AreEqual(16, builder.Paints.Paints.Length);
        Assert.AreEqual(16, builder.Instances.Count);
        Assert.AreEqual(new RenderResult { OmittedBy = RenderLimitKinds.Shapes }, builder.GetResult());
    }

    [TestMethod]
    public void UnchangedFrames_AllocateNothing()
    {
        var recorder = new PictureRecorder();
        recorder.DrawGlyphs(new(CreateFont(), 20, [1, 10, 11, 1], [new(10, 50), new(30, 50), new(60, 50), new(90, 50)]), Colors.White);
        recorder.DrawGlyphs(new(CreateFont(), 20, [1, 10, 11], [new(10, 80), new(30, 80), new(60, 80)], [new(1), default, new(2)]), Colors.White);
        var cache = new TileCache(new());
        cache.ResetAtlas(AtlasStore.DefaultMinCapacity);
        var builder = new FrameBuilder(cache);
        for (var frame = 0; frame < 5; frame++)
        {
            Build();
        }
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var frame = 0; frame < 50; frame++)
        {
            Build();
        }
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.AreNotEqual(0, builder.Instances.Count);

        void Build()
        {
            cache.BeginFrame();
            builder.Build(recorder.Content, Matrix3x2F64.Identity, s_view, hasDepth: false);
            cache.OnUploaded();
            cache.OnAtlasWritten();
        }
    }

    // Glyph 1 to 3 are outlines, 10 is made of them, and 11 is a bitmap. They have no curves, because the renderer draws those as lines.
    // The margin is how far its colors are from the smallest and the largest number.
    private static InventedFont CreateFont(float margin = 0)
        => new InventedFont(Color.FromLinear(1 - margin, margin, margin), Color.FromLinear(1 - margin, 0.8f, margin), Color.FromLinear(margin, margin, margin))
            .Add(1, new PathBuilder().AddPolygon(new(250, 0), new(650, 0), new(900, 250), new(900, 650), new(650, 900), new(250, 900), new(0, 650), new(0, 250)).Build())
            .Add(2, new PathBuilder().AddPolygon(new(275, 500), new(350, 600), new(275, 700), new(200, 600)).AddPolygon(new(625, 500), new(700, 600), new(625, 700), new(550, 600)).Build())
            .Add(3, new PathBuilder().MoveTo(new(200, 350)).LineTo(new(700, 350)).LineTo(new(450, 100)).Close().Build())
            .Add(10, new Layers(new Shape(1, new Solid(1, 1)), new Shape(2, new Solid(TextColor, 0.75f)), new Shape(3, new Solid(0, 0.5f))))
            .Add(11, s_pixels, new(8, 8), new(0, -100, 1000, 900));

    private static byte[] CreatePixels(int width, int height)
    {
        var pixels = new byte[width * height * 4];
        for (var i = 0; i < width * height; i++)
        {
            pixels[i * 4 + 1] = (byte)(i % 2 == 0 ? 255 : 80);
            pixels[i * 4 + 2] = (byte)(i * 3);
            pixels[i * 4 + 3] = 255;
        }
        return pixels;
    }

    // One glyph over the other, each as the reference paints it for an opaque text, and then with the opacity of the text as a whole.
    private static Vector4[] DrawReference(GlyphRun run, Color color, in Matrix3x2F64 matrix, SizeF64 offset = default, BlendSpace blendSpace = BlendSpace.Linear)
    {
        var isEncoded = blendSpace != BlendSpace.Linear;
        var isDisplayP3 = blendSpace == BlendSpace.EncodedDisplayP3;
        var pixels = new Vector4[Width * Height];
        for (var i = 0; i < run.Count; i++)
        {
            var position = matrix.Transform(run.Positions[i]);
            var turn = Matrix3x2F64.Identity;
            if (!run.Rotations.IsEmpty)
            {
                turn = new(run.Rotations[i].Cos, run.Rotations[i].Sin, -run.Rotations[i].Sin, run.Rotations[i].Cos, 0, 0);
            }
            else if (matrix.IsAxisAligned && run.Size <= 64)
            {
                position = new(Math.Floor(position.X * 4 + 0.5) / 4, Math.Floor(position.Y + 0.5));
            }
            position += offset;
            var toPixels = Matrix3x2F64.CreateScale(run.Size) * turn * new Matrix3x2F64(matrix.M11, matrix.M12, matrix.M21, matrix.M22, position.X, position.Y);
            var painter = new ReferenceGlyphPainter(s_view, toPixels, color.WithAlpha(1), isEncoded, isDisplayP3);
            if (!run.Source.TryPaint(run.Glyphs[i], painter))
            {
                var builder = new PathBuilder();
                run.Source.TryGetOutline(run.Glyphs[i], builder);
                painter.PushClip(builder.Build());
                painter.Fill(new GlyphColor(color.WithAlpha(1)));
                painter.PopClip();
            }
            for (var j = 0; j < pixels.Length; j++)
            {
                var source = ReferenceGlyphPainter.ToNumbers(painter[j % Width, j / Width].ToPremultiplied(), isEncoded, isDisplayP3) * color.A;
                pixels[j] = source + pixels[j] * (1 - source.W);
            }
        }
        return Array.ConvertAll(pixels, pixel => ReferenceGlyphPainter.ToLight(pixel, isEncoded, isDisplayP3));
    }

    private static void CheckPixels(Vector4[] expected, Vector4[] actual, double error, string message)
    {
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.IsLessThanOrEqualTo(error, GetError(expected[i], actual[i]), $"{message}, pixel {i % Width}, {i / Width}: {actual[i]} instead of {expected[i]}");
        }
    }

    private static double GetError(Vector4 expected, Vector4 actual)
    {
        var difference = Vector4.Abs(expected - actual);
        return Math.Max(Math.Max(difference.X, difference.Y), Math.Max(difference.Z, difference.W));
    }

    // Its paintings are files that nobody can read.
    private sealed class DamagedFont(InventedFont outlines) : GlyphSource
    {
        public override GlyphKind GetKind(uint glyph) => GlyphKind.Painting;

        public override RectF64 GetBounds(uint glyph) => outlines.GetBounds(glyph);

        public override bool TryGetOutline(uint glyph, PathBuilder builder) => outlines.TryGetOutline(glyph, builder);

        public override bool TryPaint(uint glyph, IGlyphPainter painter)
        {
            painter.DrawBitmap(GlyphBitmap.FromFile(new byte[] { 1, 2, 3 }, GetBounds(glyph)));
            return true;
        }
    }

    // Each glyph is a square with one color, as a bitmap of one pixel.
    private sealed class OnePixelFont(bool isFile, byte[] data) : GlyphSource
    {
        public override GlyphKind GetKind(uint glyph) => GlyphKind.Painting;

        public override RectF64 GetBounds(uint glyph) => new(0, -1, 1, 0);

        public override bool TryGetOutline(uint glyph, PathBuilder builder) => false;

        public override bool TryPaint(uint glyph, IGlyphPainter painter)
        {
            painter.DrawBitmap(isFile ? GlyphBitmap.FromFile(data, GetBounds(glyph)) : GlyphBitmap.FromBgra8PremultipliedEncoded(data, new(1, 1), GetBounds(glyph)));
            return true;
        }

        public override string ToString() => isFile ? "A file" : "Raw pixels";
    }

    // Each glyph is a square, and a second one that is blended with it.
    private sealed class FontWithoutGroups(BlendMode mode) : GlyphSource
    {
        public override GlyphKind GetKind(uint glyph) => GlyphKind.Painting;

        public override RectF64 GetBounds(uint glyph) => new(0, -1, 1, 0);

        public override bool TryGetOutline(uint glyph, PathBuilder builder) => false;

        public override bool TryPaint(uint glyph, IGlyphPainter painter)
        {
            Fill(new(0, -1, 0.75, -0.25), new GlyphColor(Color.FromLinear(0.9f, 0.5f, 0.1f)));
            painter.PushGroup();
            Fill(new(0.25, -0.75, 1, 0), GlyphColor.FromText(0.5f));
            painter.PopGroup(mode);
            return true;

            void Fill(RectF64 rect, GlyphColor color)
            {
                painter.PushClip(rect);
                painter.Fill(color);
                painter.PopClip();
            }
        }
    }

    private sealed class RandomGraphs(int seed)
    {
        public RandomNumbers Random { get; } = new(seed);

        public InventedFont.Paint CreateShape(bool isInOutline = false)
        {
            var paint = CreatePaint();
            if (Random.NextInt(3) == 0)
            {
                paint = new Transformed(CreateMatrix(Math.PI), paint);
            }
            var glyph = (uint)Random.NextInt(3) + 1;
            if (isInOutline)
            {
                paint = new Transformed(CreateMatrix(), new Shape(glyph % 3 + 1, paint));
            }
            paint = new Shape(glyph, paint);
            return Random.NextInt(3) == 0 ? new Transformed(CreateMatrix(), paint) : paint;
        }

        public InventedFont.Paint CreatePaint()
        {
            // The offsets of a font can be anywhere. Only if the last color goes on, all can be at the same place.
            var spread = (GradientSpread)Random.NextInt(3);
            var stops = new (double Offset, int Color, float Alpha)[2 + Random.NextInt(3)];
            var offset = Random.Next(-1, 0.5);
            var step = spread == GradientSpread.Pad && Random.NextInt(4) == 0 ? 0 : 1;
            for (var i = 0; i < stops.Length; i++)
            {
                stops[i] = (offset, Random.NextInt(4) == 0 ? TextColor : Random.NextInt(3), (float)Random.Next(0.3, 1));
                offset += step * Random.Next(0.2, 0.8);
            }
            InventedFont.Paint paint = Random.NextInt(4) switch
            {
                0 => new Solid(stops[0].Color, stops[0].Alpha),
                1 => new Linear(CreatePoint(), CreatePoint(), CreatePoint(), spread, stops),
                2 => new Radial(CreatePoint(), Random.Next(0, 300), CreatePoint(), Random.Next(0, 600), spread, stops),
                _ => new Sweep(CreatePoint(), Random.Next(0, 360), Random.Next(0, 360), spread, stops),
            };

            // Colors that repeat within a pixel become their mean, which GradientRenderingTests checks. The smallest glyphs have 50 units in a pixel, and
            // two matrices can make them smaller.
            var minLength = 150 / (stops[^1].Offset - stops[0].Offset);
            return paint switch
            {
                Linear linear when GetLength(linear) < minLength => linear with { Spread = GradientSpread.Pad },
                Radial radial when PointF64.Distance(radial.Center0, radial.Center1) + Math.Abs(radial.Radius1 - radial.Radius0) < minLength => radial with { Spread = GradientSpread.Pad },
                _ => paint,
            };

            // Across the way from the first to the third point
            static double GetLength(Linear linear)
            {
                SizeF64 way = linear.Point1 - linear.Point0, turned = linear.Point2 - linear.Point0;
                return Math.Abs(way.Width * turned.Height - way.Height * turned.Width) / turned.Length;
            }
        }

        // An outline that is turned more would leave the box of the font, which cuts it.
        private Matrix3x2F64 CreateMatrix(double maxAngle = 0.07) => Matrix3x2F64.CreateRotation(Random.Next(-maxAngle, maxAngle)) * Matrix3x2F64.CreateScale(Random.Next(0.6, 1), Random.Next(0.6, 1));

        private PointF64 CreatePoint() => new(Random.Next(100, 800), Random.Next(100, 800));
    }
}
