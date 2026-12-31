using System.Numerics;
using System.Runtime.InteropServices;
using XenoAtom.Drawing.Tests;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>
/// The shaders for common paints have no code for the rare ones: <see cref="GpuPaint.IsRare"/>. So each paint must get a shader that knows it, also in the
/// first frame, and looks the same in all of them.
/// </summary>
[TestClass]
[TestCategory("Part6")]
public sealed class RarePaintTests
{
    private const int Width = 96;
    private const int Height = 64;

    // FrameContent.AllPaints, whose shader draws everything but the effects
    private const int AllPaints = 4;

    private static readonly RectF64 s_rect = new(8, 4, 88, 60);
    private static readonly Bitmap s_image = TestImages.CreateSmooth(new(1), new(40, 28), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
    private static readonly Bitmap s_largeImage = TestImages.CreateSmooth(new(2), new(300, 200), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
    private static readonly Bitmap s_imageWithTenBits = TestImages.CreateSmooth(new(3), new(40, 28), BitmapFormat.Rgb10Srgb, BitmapAlpha.Opaque);
    private static readonly Bitmap s_wideImage = TestImages.CreateSmooth(new(4), new(40, 28), BitmapFormat.Rgba8DisplayP3, BitmapAlpha.Straight);
    private static readonly Bitmap s_brightImage = Bitmap.Create(new(9, 7), BitmapFormat.RgbaF16Linear, BitmapAlpha.PremultipliedLinear, 0, static (pixels, _) =>
    {
        var numbers = MemoryMarshal.Cast<byte, Half>(pixels);
        for (var i = 0; i < numbers.Length / 4; i++)
        {
            var color = new Vector4(i % 5 * 0.6f, i % 3 * 0.4f - 0.2f, 0.3f, 0.25f + i % 4 * 0.25f); // Brighter than white, and negative
            for (var j = 0; j < 4; j++)
            {
                numbers[i * 4 + j] = (Half)color[j];
            }
        }
    });

    private static readonly GradientStop[] s_stops =
    [
        new(0, Colors.Red.WithAlpha(0.9f)), new(0.2, Colors.Gold.WithAlpha(0.4f)), new(0.5, Colors.Teal.WithAlpha(0.7f)), new(0.7, Colors.White.WithAlpha(0.2f)), new(1, Colors.Navy.WithAlpha(0.8f)),
    ];

    // Paints of all kinds. EachKindOfPaint_IsHere fails if one is missing.
    private static readonly (string Name, bool IsRare, Action<PictureRecorder, double> Draw)[] s_paints =
    [
        ("Two colors", false, Fill(new LinearGradient(new(10, 0), new(80, 40), Colors.Red.WithAlpha(0.9f), Colors.Blue.WithAlpha(0.5f)))),
        ("Stops", false, Fill(new LinearGradient(new(10, 0), new(80, 40), s_stops))),
        ("One center", false, Fill(new RadialGradient(new(40, 30), 45, s_stops))),
        ("Sweep", false, Fill(new SweepGradient(new(40, 30), s_stops))),
        ("Two centers", true, Fill(new RadialGradient(new(30, 30), 5, new(50, 35), 40, s_stops))),
        ("Repeated line", true, Fill(new LinearGradient(new(30, 0), new(50, 10), s_stops) { Spread = GradientSpread.Repeat })),
        ("Reflected circle", true, Fill(new RadialGradient(new(40, 30), 12, s_stops) { Spread = GradientSpread.Reflect })),
        ("Image with its size", false, (recorder, opacity) => recorder.DrawImage(s_image, RectF64.FromSize(20, 10, 40, 28), new() { Opacity = opacity })),
        ("Enlarged image", false, (recorder, opacity) => recorder.DrawImage(s_image, s_rect, new() { Opacity = opacity })),
        ("Reduced image", false, (recorder, opacity) => recorder.DrawImage(s_largeImage, s_rect, new() { Opacity = opacity })),
        ("Nearest pixels", false, (recorder, opacity) => recorder.DrawImage(s_image, s_rect, new() { Opacity = opacity, Filter = ImageFilter.Nearest })),
        ("Part of an image", false, (recorder, opacity) => recorder.DrawImage(s_image, s_rect, new() { Opacity = opacity, Source = new(5.5, 4, 22, 19) })),
        ("Part of a large image", false, (recorder, opacity) => recorder.DrawImage(s_largeImage, s_rect, new() { Opacity = opacity, Source = new(100, 50, 140, 90) })),
        ("Image with ten bits", false, (recorder, opacity) => recorder.DrawImage(s_imageWithTenBits, s_rect, new() { Opacity = opacity })),
        ("Image in Display P3", true, (recorder, opacity) => recorder.DrawImage(s_wideImage, s_rect, new() { Opacity = opacity })),
        ("Cubic image", true, (recorder, opacity) => recorder.DrawImage(s_image, s_rect, new() { Opacity = opacity, Filter = ImageFilter.Cubic })),
        ("Pixelated image", true, (recorder, opacity) => recorder.DrawImage(s_image, s_rect, new() { Opacity = opacity, Filter = ImageFilter.Pixelated })),
        ("Image with one color", true, (recorder, opacity) => recorder.DrawImage(s_image, s_rect, new() { Opacity = opacity, TintColor = Colors.Teal.WithAlpha(0.8f) })),
        ("Image with one color and its size", true, (recorder, opacity) => recorder.DrawImage(s_image, RectF64.FromSize(20, 10, 40, 28), new() { Opacity = opacity, TintColor = Colors.Teal, Filter = ImageFilter.Nearest })),
        ("Bright image", true, (recorder, opacity) => recorder.DrawImage(s_brightImage, s_rect, new() { Opacity = opacity })),
        ("Nine parts", true, (recorder, opacity) => recorder.DrawImage(s_image, s_rect, new() { Opacity = opacity, NineSliceCenter = new(10, 8, 25, 20) })),
        ("Pattern without tiles", false, Fill(new ImagePattern(s_image) { TileX = ImageTile.Clamp, TileY = ImageTile.Clamp, Transform = Matrix3x2F64.CreateTranslation(20.3, 10.6) })),
        ("Repeated columns", true, Fill(new ImagePattern(s_image) { TileX = ImageTile.Repeat, TileY = ImageTile.Clamp, Transform = Matrix3x2F64.CreateScale(0.7) })),
        ("Repeated rows", true, Fill(new ImagePattern(s_image) { TileX = ImageTile.Clamp, TileY = ImageTile.Repeat, Transform = Matrix3x2F64.CreateScale(0.7) })),
        ("Mirrored columns", true, Fill(new ImagePattern(s_image) { TileX = ImageTile.Mirror, TileY = ImageTile.Clamp, Transform = Matrix3x2F64.CreateScale(0.7) })),
        ("Mirrored rows", true, Fill(new ImagePattern(s_image) { TileX = ImageTile.Clamp, TileY = ImageTile.Mirror, Transform = Matrix3x2F64.CreateScale(0.7) })),
        ("Nothing beside columns", true, Fill(new ImagePattern(s_image) { TileX = ImageTile.None, TileY = ImageTile.Clamp, Transform = Matrix3x2F64.CreateTranslation(20.3, 10.6) })),
        ("Nothing beside rows", true, Fill(new ImagePattern(s_image) { TileX = ImageTile.Clamp, TileY = ImageTile.None, Transform = Matrix3x2F64.CreateTranslation(20.3, 10.6) })),
        ("Part as a pattern", false, Fill(new ImagePattern(s_image) { Source = new(5, 4, 22, 19), Transform = Matrix3x2F64.CreateScale(2.3) })),
        ("Part that repeats", true, Fill(new ImagePattern(s_image) { Source = new(5, 4, 22, 19), TileX = ImageTile.Repeat, TileY = ImageTile.Mirror, Transform = Matrix3x2F64.CreateScale(0.7) })),
        ("Layer", false, (recorder, opacity) => DrawLayer(recorder, new() { Opacity = opacity })),
        ("Layer with a blur", false, (recorder, opacity) => DrawLayer(recorder, new() { Opacity = opacity, Blur = 3 })),
        ("Shadow", false, (recorder, opacity) => recorder.DrawShadow(new(new RectF64(20, 15, 70, 45), 6), new Shadow { Color = Colors.Black.WithAlpha((float)opacity), Blur = 8 })),
        ("Inner shadow", false, (recorder, opacity) => recorder.DrawShadow(new(new RectF64(20, 15, 70, 45), 6), new Shadow { Color = Colors.Black.WithAlpha((float)opacity), Blur = 8, IsInner = true })),
        ("Plane", false, (recorder, opacity) => DrawPlane(recorder, opacity)),
    ];

    [TestMethod]
    public void EachKindOfPaint_IsHere()
    {
        var (kinds, spreads, tiles, filters) = (new HashSet<GpuPaintKind>(), new HashSet<GradientSpread>(), new HashSet<(ImageTile, bool)>(), new HashSet<GpuImageFilter>());
        var builder = new FrameBuilder(new(new()));
        foreach (var (name, isRare, draw) in s_paints)
        {
            if (name == "Plane")
            {
                // Planes are prepared by VulkanRenderer before FrameBuilder builds; verify the paint kind is non-rare (dedicated pipeline).
                Assert.IsFalse(GpuPaint.IsRare(GpuPaint.CreateFlags(GpuPaintKind.Plane, GradientSpread.Pad, default)));
                kinds.Add(GpuPaintKind.Plane);
                continue;
            }
            builder.Build(Record(draw).Content, Matrix3x2F64.Identity, new(0, 0, Width, Height), hasDepth: false);
            Assert.AreNotEqual(0, builder.Paints.Paints.Length, name);
            Assert.AreEqual(isRare, builder.Paints.HasRarePaints, name);
            builder.Layers.Complete(builder.Draws.Count);
            builder.CompleteDraws(1);
            Assert.AreEqual(isRare, !builder.RareDraws.IsEmpty, name);
            foreach (ref readonly var paint in builder.Paints.Paints)
            {
                var kind = (GpuPaintKind)(paint.Flags & 0xFF);
                kinds.Add(kind);
                if (kind == GpuPaintKind.Image)
                {
                    tiles.Add(((ImageTile)((paint.Flags >> 8) & 0xF), false));
                    tiles.Add(((ImageTile)((paint.Flags >> 24) & 0xF), true));
                    filters.Add((GpuImageFilter)((paint.Flags >> 20) & 0xF));
                }
                else if (kind < GpuPaintKind.Shadow)
                {
                    spreads.Add((GradientSpread)((paint.Flags >> 8) & 0xF));
                }
            }
        }
        CollectionAssert.IsSubsetOf(Enum.GetValues<GpuPaintKind>(), kinds.ToArray());
        CollectionAssert.IsSubsetOf(Enum.GetValues<GradientSpread>(), spreads.ToArray());
        CollectionAssert.IsSubsetOf(Enum.GetValues<ImageTile>().SelectMany(static tile => new[] { (tile, false), (tile, true) }).ToArray(), tiles.ToArray());
        CollectionAssert.IsSubsetOf(Enum.GetValues<GpuImageFilter>(), filters.ToArray());

        // A frame without rare paints after one that had some
        builder.Build(Record(s_paints[0].Draw).Content, Matrix3x2F64.Identity, new(0, 0, Width, Height), hasDepth: false);
        Assert.IsFalse(builder.Paints.HasRarePaints);
    }

    [TestMethod]
    public void CommonShapes_OnlyNeedWhatTheyHave()
    {
        // A repeated background does not give the shader with images to the text over it.
        Check(false, false, "Repeated columns", "Repeated line");
        Check(false, true, "Repeated columns", "Two colors");
        Check(true, false, "Nine parts", "Repeated line", "Enlarged image");
        Check(true, false, "Repeated line", "Layer");
        Check(true, true, "Repeated line", "Layer", "Sweep");
        Check(false, false, "Repeated line", "Shadow"); // An effect has its own pipeline

        static void Check(bool hasImages, bool hasGradients, params string[] names)
        {
            var builder = new FrameBuilder(new(new()));
            var recorder = Record([.. names.Select(static name => s_paints.Single(paint => paint.Name == name).Draw)]);
            recorder.FillEllipse(s_rect, Colors.Teal);
            builder.Build(recorder.Content, Matrix3x2F64.Identity, new(0, 0, Width, Height), hasDepth: false);
            builder.Layers.Complete(builder.Draws.Count);
            builder.CompleteDraws(1);
            Assert.AreEqual((hasImages, hasGradients), (builder.HasCommonImages, builder.HasCommonGradients), string.Join(", ", names));
        }
    }

    [TestMethod]
    public void WhatNobodyKnows_IsRare()
    {
        // Numbers that are not used yet: a kind, a spread, a tile and a filter
        const uint Image = (uint)GpuPaintKind.Image;
        foreach (var flags in (uint[])[0, 7, 100, 133, 255, (uint)GpuPaintKind.LinearStops | 7 << 8, (uint)GpuPaintKind.SweepStops | 9 << 8, Image | 9 << 8, Image | 9 << 24, Image | 9 << 20])
        {
            Assert.IsTrue(GpuPaint.IsRare(flags), flags.ToString("X"));
        }

        // The target is the same for all paints of a frame.
        for (var target = 0u; target < 16; target++)
        {
            Assert.IsFalse(GpuPaint.IsRare(GpuPaint.CreateFlags(GpuPaintKind.CircleStops, GradientSpread.Pad, (GpuPaintTarget)target)));
            Assert.IsFalse(GpuPaint.IsRare(GpuPaint.CreateFlags(GpuPaintKind.Image, GradientSpread.Pad, (GpuPaintTarget)target)));
        }
    }

    [TestMethod]
    [DataRow(BlendSpace.Linear, false, false)]
    [DataRow(BlendSpace.Linear, true, false)]
    [DataRow(BlendSpace.Linear, false, true)]
    [DataRow(BlendSpace.EncodedSrgb, false, false)]
    [DataRow(BlendSpace.EncodedSrgb, true, false)]
    [DataRow(BlendSpace.EncodedSrgb, false, true)]
    public void EachPaint_LooksTheSameInItsShader(BlendSpace space, bool hasDepth, bool isArea)
    {
        // One renderer has exactly the pipelines that a frame asks for, and the other one those for all paints. Then each rare paint is beside a common one.
        using var target = new GpuTarget(Width, Height, hasDepth, PixelFormat.R16_G16_B16_A16_UNorm);
        using var rented = RendererPool.Rent(out var renderer);
        (renderer.WaitsForAreas, renderer.MinAreaPixels, renderer.MinCommonPixels) = (true, isArea ? 1 : long.MaxValue, 1);
        using var rentedReference = RentReference(out var reference);
        var options = new RenderOptions { BlendSpace = space, Background = Colors.LightGray };
        for (var i = 0; i < s_paints.Length; i++)
        {
            Check(target, renderer, reference, options, s_paints[i].Name, Record(s_paints[i].Draw));
        }
        for (var i = 0; i < s_paints.Length; i++)
        {
            if (s_paints[i].IsRare)
            {
                var other = i * 5 % s_paints.Length;
                Check(target, renderer, reference, options, $"{s_paints[i].Name}, then {s_paints[other].Name}", Record(s_paints[i].Draw, s_paints[other].Draw));
                Check(target, renderer, reference, options, $"{s_paints[other].Name}, then {s_paints[i].Name}", Record(s_paints[other].Draw, s_paints[i].Draw));
            }
        }
    }

    [TestMethod]
    [DataRow(BlendSpace.Linear, false)]
    [DataRow(BlendSpace.Linear, true)]
    [DataRow(BlendSpace.EncodedSrgb, false)]
    [DataRow(BlendSpace.EncodedSrgb, true)]
    public void RarePaint_IsRightInTheFirstFrames(BlendSpace space, bool isArea)
    {
        // No frame waits for the pipeline of an area. Until it is there, the one for all shapes of the frame draws it, so this one must know the paint too.
        using var target = new GpuTarget(Width, Height, format: PixelFormat.R16_G16_B16_A16_UNorm);
        using var rentedReference = RentReference(out var reference);
        var options = new RenderOptions { BlendSpace = space, Background = Colors.LightGray };
        foreach (var (name, isRare, draw) in s_paints)
        {
            if (!isRare)
            {
                continue;
            }
            using var renderer = new VulkanRenderer(GpuTarget.Device) { MinAreaPixels = isArea ? 1 : long.MaxValue }; // One without pipelines
            Check(target, renderer, reference, options, $"{name}, first frame", Record(draw));
            Check(target, renderer, reference, options, $"{name}, second frame", Record(draw, s_paints[0].Draw));
        }

        // The first rare paint comes after frames without one, whose pipelines do not know it.
        using var other = new VulkanRenderer(GpuTarget.Device) { MinAreaPixels = isArea ? 1 : long.MaxValue };
        Check(target, other, reference, options, "Common paint", Record(s_paints[0].Draw));
        foreach (var (name, isRare, draw) in s_paints)
        {
            if (isRare)
            {
                Check(target, other, reference, options, $"{name}, after a common paint", Record(draw));
            }
        }
    }

    [TestMethod]
    [DataRow(RandomSceneParts.Gradients, true, PixelFormat.R8_G8_B8_A8_UNorm_SRgb)]
    [DataRow(RandomSceneParts.Gradients | RandomSceneParts.Images, false, PixelFormat.R8_G8_B8_A8_UNorm)]
    [DataRow(RandomSceneParts.Clips | RandomSceneParts.Text, true, PixelFormat.R8_G8_B8_A8_UNorm)]
    [DataRow(RandomSceneParts.Gradients | RandomSceneParts.Images | RandomSceneParts.Clips | RandomSceneParts.Shadows, true, PixelFormat.R8_G8_B8_A8_UNorm_SRgb)]
    [DataRow(RandomSceneParts.Gradients | RandomSceneParts.Images | RandomSceneParts.Clips | RandomSceneParts.Layers | RandomSceneParts.Modes, false, PixelFormat.R8_G8_B8_A8_UNorm_SRgb)]
    [DataRow(RandomSceneParts.All, true, PixelFormat.R8_G8_B8_A8_UNorm)]
    public void RareAndCommonShapes_KeepTheirOrder(RandomSceneParts parts, bool hasDepth, PixelFormat format)
    {
        // Rare and common shapes over each other, in any order. Each limit divides them in another way, and with the last one all have the same shader.
        using var target = new GpuTarget(Width, Height, hasDepth, format);
        using var rented = RendererPool.Rent(out var renderer);
        using var rentedReference = RentReference(out var reference);
        renderer.MinAreaPixels = long.MaxValue;
        var (recorder, draws) = (new PictureRecorder(), new Dictionary<long, int>());
        for (var seed = 0; seed < 25; seed++)
        {
            recorder.Clear();
            new RandomScene(seed, new(Width, Height), 30, parts).Record(recorder);
            var options = new RenderOptions { BlendSpace = seed % 2 == 0 ? BlendSpace.Linear : BlendSpace.EncodedSrgb, Background = Colors.LightGray };
            foreach (var pixels in (long[])[1, 1000, long.MaxValue])
            {
                // Both have drawn the scene as often: from the second frame on, tiles come from the atlas.
                var expected = target.Draw<uint>(commands => reference.Render(commands, target.Framebuffer, recorder, options));
                renderer.MinCommonPixels = pixels;
                var actual = target.Draw<uint>(commands => renderer.Render(commands, target.Framebuffer, recorder, options));
                draws[pixels] = draws.GetValueOrDefault(pixels) + renderer.PipelineChanges;
                for (var i = 0; i < expected.Length; i++)
                {
                    for (var shift = 0; shift < 32; shift += 8)
                    {
                        var difference = Math.Abs((int)(expected[i] >> shift & 0xFF) - (int)(actual[i] >> shift & 0xFF));
                        Assert.IsLessThanOrEqualTo(1, difference, $"Scene {seed}, limit {pixels}, pixel {i % Width}, {i / Width}: {actual[i]:X8} instead of {expected[i]:X8}");
                    }
                }
            }
        }
        Assert.IsGreaterThan(draws[1000], draws[1]);
        Assert.IsGreaterThan(draws[long.MaxValue], draws[1000]);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void OnlyRareShapes_HaveTheShaderForAllPaints(bool hasDepth)
    {
        using var target = new GpuTarget(Width, Height, hasDepth);
        using var rented = RendererPool.Rent(out var renderer);
        renderer.MinCommonPixels = 100;
        var rare = new LinearGradient(new(0, 0), new(5, 5), Colors.Red.WithAlpha(0.5f), Colors.Blue) { Spread = GradientSpread.Repeat };
        var path = new PathBuilder().MoveTo(new(20, 2)).LineTo(new(60, 30)).LineTo(new(10, 60)).Close().Build();
        var (color, solid) = (Colors.Teal.WithAlpha(0.5f), Colors.Orange);

        Check(1, recorder => FillAll(recorder, color, color));
        Check(1, recorder => FillAll(recorder, rare, rare));
        Check(2, recorder => FillAll(recorder, rare, color));
        Check(3, recorder => FillAll(recorder, color, rare, color));
        Check(5, recorder => FillAll(recorder, color, rare, rare, color, rare, color));
        Check(hasDepth ? 4 : 3, recorder => FillAll(recorder, solid, rare, color)); // With a depth, an opaque one is drawn before all others

        // Too few pixels are not worth another draw call.
        Check(1, recorder =>
        {
            FillAll(recorder, rare);
            recorder.FillRect(new(3, 3, 12, 12), color);
            FillAll(recorder, rare);
        });

        // A clip by a path, and what is drawn after it
        Check(2, recorder =>
        {
            using (recorder.Clip(path))
            {
                recorder.FillRect(new(12, 40, 14, 58), color); // Everywhere at the edge of the clip
            }
            FillAll(recorder, color);
        });

        // Without a limit of the test, they are worth it while there are few of them.
        renderer.MinCommonPixels = null;
        Check(2 * InstanceRuns.MaxSeparateGroups, recorder => TakeTurns(recorder, InstanceRuns.MaxSeparateGroups));
        Check(1, recorder => TakeTurns(recorder, InstanceRuns.MaxSeparateGroups + 1));

        void TakeTurns(PictureRecorder recorder, int count)
        {
            for (var i = 0; i < count; i++)
            {
                FillAll(recorder, rare);
                recorder.FillRect(new(3, 3, 12, 12), color);
            }
        }

        void Check(int expected, Action<PictureRecorder> draw)
        {
            var recorder = new PictureRecorder();
            draw(recorder);
            target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, default));
            Assert.AreEqual(expected, renderer.PipelineChanges);
        }

        static void FillAll(PictureRecorder recorder, params ReadOnlySpan<Paint> paints)
        {
            foreach (var paint in paints)
            {
                recorder.FillRect(new(4.5, 4.5, 60.5, 50.5), paint);
            }
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ManyShadows_ShareTheirShaderWithSmallShapes(bool hasDepth)
    {
        // Cards with a shadow each. The order of the pixels stays the same, also where a card covers the shadow of the one before.
        using var target = new GpuTarget(Width, Height, hasDepth);
        using var rented = RendererPool.Rent(out var renderer);
        using var rentedReference = RentReference(out var reference);
        var shadow = new Shadow { Color = Colors.Black.WithAlpha(0.5), Offset = new(1, 2), Blur = 5 };
        const int Few = InstanceRuns.MaxSeparateGroups;

        // While there are few of them, all other shapes have the faster shader.
        Check(2, 1);
        Check(2 * Few, Few);
        Check(2, Few + 1); // The last card comes after all shadows

        // A large shape is worth it.
        renderer.MinCommonPixels = 100;
        Check(2 * (Few + 1), Few + 1);

        void Check(int expected, int count)
        {
            var recorder = new PictureRecorder();
            for (var i = 0; i < count; i++)
            {
                var card = new RoundedRectF64(new RectF64(5.5 + 2 * i, 6.5 + i, 25.5 + 2 * i, 22.5 + i), 3);
                recorder.DrawShadow(card, shadow);
                recorder.FillRoundedRect(card, (i % 2 == 0 ? Colors.Teal : Colors.Orange).WithAlpha(0.75f));
            }
            var pixels = target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, default));
            Assert.AreEqual(expected, renderer.PipelineChanges, $"{count} cards");
            var expectedPixels = target.Draw(commands => reference.Render(commands, target.Framebuffer, recorder, default));
            for (var i = 0; i < pixels.Length; i++)
            {
                Assert.IsLessThanOrEqualTo(1e-3f, Vector4.Distance(expectedPixels[i], pixels[i]), $"{count} cards, pixel {i % Width}, {i / Width}: {pixels[i]} instead of {expectedPixels[i]}");
            }
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void OnlyShapesInClips_HaveTheShaderForClips(bool hasDepth)
    {
        using var target = new GpuTarget(Width, Height, hasDepth);
        using var rented = RendererPool.Rent(out var renderer);
        using var rentedReference = RentReference(out var reference);
        Paint color = Colors.Teal.WithAlpha(0.5f), gradient = new LinearGradient(new(0, 0), new(Width, 0), Colors.Red.WithAlpha(0.5f), Colors.Blue);
        Paint image = new ImagePattern(Bitmap.Create(new(8, 8), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight, 0, static (pixels, _) => new Random(1).NextBytes(pixels))) { TileX = ImageTile.Clamp, TileY = ImageTile.Clamp };
        var rare = new LinearGradient(new(0, 0), new(5, 5), Colors.Red.WithAlpha(0.5f), Colors.Blue) { Spread = GradientSpread.Repeat };

        Check(1, recorder => Fill(recorder, color));
        Check(1, recorder => FillInClip(recorder, color, gradient));
        foreach (var paint in (Paint[])[color, gradient, image, Colors.Orange])
        {
            // In the middle of a run. With a depth, the inside of an opaque shape has a draw call of its own.
            Check(hasDepth && paint == Colors.Orange ? 4 : 3, recorder =>
            {
                Fill(recorder, color);
                FillInClip(recorder, paint);
                Fill(recorder, gradient);
            });
        }

        // The shader for all paints knows the clips too.
        Check(3, recorder =>
        {
            Fill(recorder, color);
            FillInClip(recorder, rare);
            Fill(recorder, color);
        });
        Check(5, recorder =>
        {
            Fill(recorder, color);
            FillInClip(recorder, color, rare, color);
            Fill(recorder, color);
        });

        // With many groups, all shapes have the shader for clips.
        Check(2 * InstanceRuns.MaxSeparateGroups, recorder => TakeTurns(recorder, InstanceRuns.MaxSeparateGroups));
        Check(1, recorder => TakeTurns(recorder, InstanceRuns.MaxSeparateGroups + 1));

        void TakeTurns(PictureRecorder recorder, int count)
        {
            for (var i = 0; i < count; i++)
            {
                FillInClip(recorder, i % 2 == 0 ? color : image);
                Fill(recorder, gradient);
            }
        }

        void Check(int expected, Action<PictureRecorder> draw)
        {
            var recorder = new PictureRecorder();
            draw(recorder);
            var pixels = target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, default));
            Assert.AreEqual(expected, renderer.PipelineChanges);
            var expectedPixels = target.Draw(commands => reference.Render(commands, target.Framebuffer, recorder, default));
            for (var i = 0; i < pixels.Length; i++)
            {
                Assert.IsLessThanOrEqualTo(1e-3f, Vector4.Distance(expectedPixels[i], pixels[i]), $"Pixel {i % Width}, {i / Width}: {pixels[i]} instead of {expectedPixels[i]}");
            }
        }

        static void Fill(PictureRecorder recorder, Paint paint) => recorder.FillRoundedRect(new(new RectF64(4.5, 4.5, 60.5, 50.5), 6), paint);

        static void FillInClip(PictureRecorder recorder, params ReadOnlySpan<Paint> paints)
        {
            using var clip = recorder.Clip(new RoundedRectF64(new(10.5, 8.5, 50.5, 44.5), 12));
            foreach (var paint in paints)
            {
                Fill(recorder, paint);
            }
        }
    }

    [TestMethod]
    [DataRow(BlendSpace.Linear)]
    [DataRow(BlendSpace.EncodedSrgb)]
    public void SeamlessLayer_KnowsRarePaints(BlendSpace space)
    {
        using var target = new GpuTarget(Width, Height, format: PixelFormat.R16_G16_B16_A16_UNorm);
        using var rented = RendererPool.Rent(out var renderer);
        using var rentedReference = RentReference(out var reference);
        var options = new RenderOptions { BlendSpace = space, Background = Colors.LightGray };
        foreach (var (name, _, draw) in s_paints)
        {
            var recorder = new PictureRecorder();
            using (recorder.Layer(new LayerOptions { IsSeamless = true }))
            {
                draw(recorder, 0.8);
                recorder.FillEllipse(new(30, 20, 60.5, 50.5), Colors.Orange.WithAlpha(0.5f));
            }
            Check(target, renderer, reference, options, name, recorder);
        }
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void SeamlessLayer_KnowsPaintOnlyUsedInAClip(bool image, bool rounded)
    {
        using var target = new GpuTarget(Width, Height, format: PixelFormat.R16_G16_B16_A16_Float);
        using var rented = RendererPool.Rent(out var renderer);
        using var rentedReference = RentReference(out var reference);
        var recorder = new PictureRecorder();
        // Clip the layer too, so no draw outside a clip needs an image, not even the one of the layer.
        using (recorder.Clip(new RoundedRectF64(s_rect, 8)))
        using (recorder.Layer(new LayerOptions { IsSeamless = true }))
        {
            recorder.FillRect(s_rect, Colors.White);
            // In a seamless layer a curved clip uses tiles. A turned rectangle still uses its formula.
            using var clip = rounded ? recorder.Clip(new RoundedRectF64(s_rect, 12)) : recorder.Clip(s_rect, Matrix3x2F64.CreateRotation(0.1, new(48, 32)));
            if (image)
            {
                recorder.DrawImage(s_image, s_rect);
            }
            else
            {
                recorder.FillRect(s_rect, new LinearGradient(new(8, 0), new(88, 0), Colors.Red, Colors.Blue));
            }
        }
        Check(target, renderer, reference, default, image ? "Image" : "Gradient", recorder);
    }

    [TestMethod]
    public void BothKindsOfNumbers_CanTakeTurns()
    {
        // The same target gets linear light in one frame and the numbers of sRGB in the next one, whose pipelines are others.
        using var target = new GpuTarget(Width, Height, format: PixelFormat.R16_G16_B16_A16_Float);
        using var rented = RendererPool.Rent(out var renderer);
        (renderer.WaitsForAreas, renderer.MinAreaPixels) = (true, 1);
        using var rentedReference = RentReference(out var reference);
        for (var i = 0; i < 2 * s_paints.Length; i++)
        {
            foreach (var isSeamless in (bool[])[false, true])
            {
                var recorder = new PictureRecorder();
                using (isSeamless ? recorder.Layer(new LayerOptions { IsSeamless = true }) : default)
                {
                    s_paints[i / 2].Draw(recorder, 0.6);
                }
                Check(target, renderer, reference, new() { BlendSpace = i % 2 == 0 ? BlendSpace.Linear : BlendSpace.EncodedSrgb }, s_paints[i / 2].Name, recorder);
            }
        }
    }

    // Draws everything with the shader for all paints, and nothing as a large area.
    private static RendererPool.Rented RentReference(out VulkanRenderer renderer)
    {
        var rented = RendererPool.Rent(out renderer);
        (renderer.MinContent, renderer.MinAreaPixels) = (AllPaints, long.MaxValue);
        return rented;
    }

    private static Action<PictureRecorder, double> Fill(Paint paint) => (recorder, opacity) => recorder.FillRect(s_rect, paint.MultiplyOpacity((float)opacity));

    private static void DrawLayer(PictureRecorder recorder, LayerOptions options)
    {
        using var layer = recorder.Layer(options);
        recorder.FillRect(new(20, 10, 60, 40), Colors.Red);
        recorder.FillRect(new(40, 20, 80, 55), Colors.Teal.WithAlpha(0.6f));
    }

    private static void DrawPlane(PictureRecorder recorder, double opacity)
    {
        var m = Matrix4x4F64.CreateRotationY(0.35) * Matrix4x4F64.CreatePerspective(240) * Matrix4x4F64.CreateTranslation(48, 32, 0);
        using var layer = opacity < 1 ? recorder.Layer(opacity) : default;
        using var plane = recorder.Plane(m);
        recorder.FillRect(new(-24, -18, 24, 18), Colors.SteelBlue);
    }

    // Each one as it is, which can be opaque, and transparent.
    private static PictureRecorder Record(params ReadOnlySpan<Action<PictureRecorder, double>> draws)
    {
        var recorder = new PictureRecorder();
        foreach (var draw in draws)
        {
            draw(recorder, 1);
            draw(recorder, 0.6);
        }
        return recorder;
    }

    private static void Check(GpuTarget target, VulkanRenderer renderer, VulkanRenderer reference, RenderOptions options, string name, PictureRecorder recorder)
    {
        var expected = Draw(reference);
        var actual = Draw(renderer);
        var isVisible = false;
        for (var i = 0; i < expected.Length; i++)
        {
            isVisible |= expected[i] != expected[0];
            var error = Vector4.Abs(expected[i] - actual[i]);
            Assert.IsLessThanOrEqualTo(1e-3f, Math.Max(Math.Max(error.X, error.Y), Math.Max(error.Z, error.W)), $"{name}, pixel {i % Width}, {i / Width}: {actual[i]} instead of {expected[i]}");
        }
        Assert.IsTrue(isVisible, name);

        Vector4[] Draw(VulkanRenderer renderer) => target.Framebuffer.ColorTargets[0].Target.Format == PixelFormat.R16_G16_B16_A16_Float
            ? [.. target.Draw<(Half X, Half Y, Half Z, Half W)>(commands => renderer.Render(commands, target.Framebuffer, recorder, options)).Select(static pixel => new Vector4((float)pixel.X, (float)pixel.Y, (float)pixel.Z, (float)pixel.W))]
            : [.. target.Draw<(ushort X, ushort Y, ushort Z, ushort W)>(commands => renderer.Render(commands, target.Framebuffer, recorder, options)).Select(static pixel => new Vector4(pixel.X, pixel.Y, pixel.Z, pixel.W) / ushort.MaxValue)];
    }
}
