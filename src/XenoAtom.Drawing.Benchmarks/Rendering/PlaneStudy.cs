// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Globalization;
using XenoAtom.Drawing.Benchmarks.Scenes;
using XenoAtom.Drawing.Text;
using XenoAtom.Drawing.Vulkan;
using XenoAtom.Drawing.Vulkan.Tests;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>
/// Measures perspective plane rendering (1 card of 800×600 and 20 cards of 200×200, with and without text)
/// on GPU and CPU (1 thread and 8 threads), plus the GPU cost of copying level 0 into the mipmapped plane texture.
/// </summary>
internal static class PlaneStudy
{
    private const int Width = Scene.Width;   // 1280
    private const int Height = Scene.Height; // 720
    private const int SpaceWidth = 3072;
    private const int SpaceHeight = 2048;

    public static void Run(string[] arguments)
    {
        if (arguments is ["steps", ..])
        {
            RunScaleStepsStudy();
            return;
        }
        if (arguments is ["spaces", ..])
        {
            RunSpaces();
            return;
        }
        RunSinglePlanes();
        Console.WriteLine();
        RunSpaces();
    }

    private static void RunSinglePlanes()
    {
        SceneText.LoadFonts();
        using var builder = new TextLayoutBuilder(FontCollection.Empty);
        var titleStyle = new TextStyle(new Font(SceneText.Regular.Face, 28), Colors.White);
        var bodyStyle = new TextStyle(new Font(SceneText.Regular.Face, 16), Color.FromSrgb(235, 240, 250));
        var cardTitleStyle = new TextStyle(new Font(SceneText.Regular.Face, 16), Colors.White);
        var cardBodyStyle = new TextStyle(new Font(SceneText.Regular.Face, 12), Color.FromSrgb(225, 232, 245));

        var bigTitle = builder.Clear().Append("Perspective Card — 800 × 600", titleStyle).Build(new() { MaxWidth = 740 });
        var bigBody = builder.Clear().Append(SceneText.CreateText(18, 80), bodyStyle).Build(new() { MaxWidth = 740 });
        var smallTitle = builder.Clear().Append("Card Title", cardTitleStyle).Build(new() { MaxWidth = 176 });
        var smallBody = builder.Clear().Append(SceneText.CreateText(24, 18), cardBodyStyle).Build(new() { MaxWidth = 176 });

        var floor = RecordRecedingFloor(out var floorContent, out var floorPage, out var floorK);

        (string Name, Picture Picture, Size32 ContentSize, Size32 PageSize, int CopyCount)[] cases =
        [
            ("1 card 800x600 (shapes)", RecordSingleCard(800, 600, null, null), new(800, 600), new(800, 600), 1),
            ("1 card 800x600 (with text)", RecordSingleCard(800, 600, bigTitle, bigBody), new(800, 600), new(800, 600), 1),
            ("20 cards 200x200 (shapes)", RecordGridCards(200, 200, null, null), new(200, 200), new(200, 200), 20),
            ("20 cards 200x200 (with text)", RecordGridCards(200, 200, smallTitle, smallBody), new(200, 200), new(200, 200), 20),
            ($"Floor to horizon (k={floorK}, {floorContent.Width}x{floorContent.Height}->{floorPage.Width}x{floorPage.Height})", floor, floorContent, floorPage, 1),
        ];

        Console.WriteLine("| Case | GPU wall (ms) | GPU time (ms) | CopyTexture (ms) | Copy % | CPU 1T (ms) | CPU 8T (ms) | CPU bytes/frame |");
        Console.WriteLine("|---|--:|--:|--:|--:|--:|--:|--:|");

        using var manager = GraphicsManager.Create();
        using var device = GpuChoice.GetAdapter(manager).CreateDevice();

        foreach (var (name, picture, contentSize, pageSize, copyCount) in cases)
        {
            var (gpuWall, gpuTime) = MeasureGpu(device, picture);
            var copyTime = MeasureCopyTexture(device, contentSize, pageSize, copyCount);
            var copyPct = gpuTime > 0 ? 100.0 * copyTime / gpuTime : 0.0;
            var (cpu1, bytes1) = MeasureCpu(picture, threads: 1);
            var (cpu8, _) = MeasureCpu(picture, threads: 8);

            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"| {name} | {gpuWall:F3} | {gpuTime:F3} | {copyTime:F3} | {copyPct:F1}% | {cpu1:F3} | {cpu8:F3} | {bytes1:N0} |"));
        }
    }

    private static Picture RecordRecedingFloor(out Size32 contentSize, out Size32 pageSize, out int maxLevel)
    {
        var floorBounds = new RectF64(-600, -14_000, 600, 300);
        var m = Matrix4x4F64.CreateRotationX(1.42)
            * Matrix4x4F64.CreateTranslation(0, 120, -320)
            * Matrix4x4F64.CreatePerspective(450)
            * Matrix4x4F64.CreateTranslation(Width * 0.5, Height * 0.5, 0);

        Span<PointF64> verts = stackalloc PointF64[PlaneMath.MaxClippedVertices];
        if (PlaneMath.TryPlanPage(floorBounds, default, m, new PlaneOptions { Scale = 1.0 },
            new RectF64(0, 0, Width, Height), PlaneMath.DefaultMaxSide, PlaneMath.MaxPagePixels,
            verts, out _, out var plan))
        {
            contentSize = new(plan.ContentWidth, plan.ContentHeight);
            pageSize = new(plan.PageWidth, plan.PageHeight);
            maxLevel = plan.MaxLevel;
        }
        else
        {
            contentSize = pageSize = new(1, 1);
            maxLevel = 0;
        }

        var rec = new PictureRecorder();
        using (rec.Plane(m, new PlaneOptions { Scale = 1.0 }))
        {
            rec.FillRect(floorBounds, Color.FromSrgb(34, 42, 58));
            for (var y = -14_000; y < 300; y += 200)
            {
                for (var x = -600; x < 600; x += 200)
                {
                    if ((((x + 600) / 200 + (y + 14_000) / 200) & 1) == 0)
                    {
                        rec.FillRect(new RectF64(x, y, x + 200, y + 200), Color.FromSrgb(58, 76, 108));
                    }
                }
            }
            rec.StrokeRect(floorBounds, new Stroke(8), Colors.Coral);
        }
        return rec.Finish();
    }

    private static Picture RecordSingleCard(double cardW, double cardH, TextLayout? title, TextLayout? body)
    {
        var rec = new PictureRecorder();
        var m = Matrix4x4F64.CreateTranslation(-cardW * 0.5, -cardH * 0.5, 0)
            * Matrix4x4F64.CreateRotationY(0.32)
            * Matrix4x4F64.CreateRotationX(-0.12)
            * Matrix4x4F64.CreatePerspective(900)
            * Matrix4x4F64.CreateTranslation(Width * 0.5, Height * 0.5, 0);

        using (rec.Plane(m))
        {
            var rect = new RectF64(0, 0, cardW, cardH);
            rec.FillRoundedRect(new RoundedRectF64(rect, 18),
                new LinearGradient(new(0, 0), new(cardW, cardH), [new(0, Color.FromSrgb(32, 54, 102)), new(1, Color.FromSrgb(18, 108, 128))]));
            rec.FillRoundedRect(new RoundedRectF64(new(24, 24, cardW - 24, 88), 10), Colors.White.WithAlpha(0.14));
            rec.FillEllipse(new RectF64(cardW - 140, cardH - 140, cardW - 32, cardH - 32), Colors.Coral.WithAlpha(0.85));
            rec.StrokeRoundedRect(new RoundedRectF64(rect, 18), new Stroke(2), Colors.White.WithAlpha(0.35));
            title?.Draw(rec, Matrix3x2F64.CreateTranslation(36, 36));
            body?.Draw(rec, Matrix3x2F64.CreateTranslation(36, 112));
        }
        return rec.Finish();
    }

    private static Picture RecordGridCards(double cardW, double cardH, TextLayout? title, TextLayout? body)
    {
        var rec = new PictureRecorder();
        const int cols = 5, rows = 4;
        var spacingX = 240.0;
        var spacingY = 170.0;
        var startX = (Width - (cols - 1) * spacingX) * 0.5;
        var startY = (Height - (rows - 1) * spacingY) * 0.5;

        for (var r = 0; r < rows; r++)
        {
            for (var c = 0; c < cols; c++)
            {
                var idx = r * cols + c;
                var angleY = -0.35 + 0.175 * c;
                var angleX = -0.18 + 0.12 * r;
                var m = Matrix4x4F64.CreateTranslation(-cardW * 0.5, -cardH * 0.5, 0)
                    * Matrix4x4F64.CreateRotationY(angleY)
                    * Matrix4x4F64.CreateRotationX(angleX)
                    * Matrix4x4F64.CreatePerspective(700)
                    * Matrix4x4F64.CreateTranslation(startX + c * spacingX, startY + r * spacingY, 0);

                var c0 = Color.FromSrgb((byte)(40 + idx * 9 % 140), (byte)(70 + idx * 17 % 120), (byte)(120 + idx * 13 % 110));
                var c1 = Color.FromSrgb((byte)(20 + idx * 7 % 80), (byte)(40 + idx * 11 % 100), (byte)(80 + idx * 19 % 130));
                using (rec.Plane(m))
                {
                    var rect = new RectF64(0, 0, cardW, cardH);
                    rec.FillRoundedRect(new RoundedRectF64(rect, 12), new LinearGradient(new(0, 0), new(cardW, cardH), [new(0, c0), new(1, c1)]));
                    rec.FillRoundedRect(new RoundedRectF64(new(10, 10, cardW - 10, 40), 6), Colors.White.WithAlpha(0.16));
                    rec.StrokeRoundedRect(new RoundedRectF64(rect, 12), new Stroke(1.5), Colors.White.WithAlpha(0.3));
                    title?.Draw(rec, Matrix3x2F64.CreateTranslation(14, 14));
                    body?.Draw(rec, Matrix3x2F64.CreateTranslation(14, 52));
                }
            }
        }
        return rec.Finish();
    }

    private static (double WallMs, double GpuMs) MeasureGpu(GraphicsDevice device, Picture picture)
    {
        using var renderer = new VulkanRenderer(device);
        using var texture = device.CreateTexture(TextureDescription.Texture2D(Width, Height, 1, 1, PixelFormat.R8_G8_B8_A8_UNorm_SRgb, TextureUsage.RenderTarget));
        using var depth = device.CreateTexture(TextureDescription.Texture2D(Width, Height, 1, 1, PixelFormat.D32_Float_S8_UInt, TextureUsage.DepthStencil));
        using var fb = device.CreateFramebuffer(new FramebufferDescription(depth, texture));
        using var cmd = device.CreateCommandBuffer();
        using var queries = device.CreateTimestampQueryPool(2);
        var options = new RenderOptions { Background = Color.FromSrgb(20, 22, 28) };

        var wallTimes = new List<double>(128);
        var gpuTimes = new List<double>(128);
        const int warmup = 10, runs = 40;
        for (var i = 0; i < warmup + runs; i++)
        {
            var start = Stopwatch.GetTimestamp();
            cmd.Begin(CommandBufferBeginFlags.OneTime);
            cmd.WriteTimestamp(queries, 0, GraphicsPipelineStage.TopOfPipe);
            renderer.Render(cmd, fb, picture, options);
            cmd.WriteTimestamp(queries, 1, GraphicsPipelineStage.BottomOfPipe);
            cmd.End();
            device.Submit(cmd).Wait();
            var wall = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            cmd.Reset();

            if (i >= warmup)
            {
                wallTimes.Add(wall);
                if (queries.TryGetTimestamp(0, out var t0) && queries.TryGetTimestamp(1, out var t1))
                {
                    gpuTimes.Add((t1 - t0).TotalMilliseconds);
                }
            }
        }
        device.WaitForIdle();
        wallTimes.Sort();
        gpuTimes.Sort();
        return (wallTimes[wallTimes.Count / 2], gpuTimes.Count > 0 ? gpuTimes[gpuTimes.Count / 2] : double.NaN);
    }

    private static double MeasureCopyTexture(GraphicsDevice device, Size32 contentSize, Size32 pageSize, int count)
    {
        var levels = ImageLevels.GetCount(pageSize, isShared: false);
        using var src = device.CreateTexture(TextureDescription.Texture2D((uint)pageSize.Width, (uint)pageSize.Height, 1, 1, PixelFormat.R16_G16_B16_A16_Float, TextureUsage.RenderTarget | TextureUsage.Sampled));
        using var dst = device.CreateTexture(TextureDescription.Texture2D((uint)pageSize.Width, (uint)pageSize.Height, (uint)levels, 1, PixelFormat.R16_G16_B16_A16_Float, TextureUsage.Sampled | TextureUsage.Storage));
        using var cmd = device.CreateCommandBuffer();
        using var queries = device.CreateTimestampQueryPool(2);

        var gpuTimes = new List<double>(128);
        const int warmup = 10, runs = 40;
        for (var i = 0; i < warmup + runs; i++)
        {
            cmd.Begin(CommandBufferBeginFlags.OneTime);
            cmd.WriteTimestamp(queries, 0, GraphicsPipelineStage.TopOfPipe);
            for (var c = 0; c < count; c++)
            {
                VulkanRenderer.CopyPageWithPadding(cmd, src, dst, contentSize, pageSize);
            }
            cmd.WriteTimestamp(queries, 1, GraphicsPipelineStage.BottomOfPipe);
            cmd.End();
            device.Submit(cmd).Wait();
            cmd.Reset();

            if (i >= warmup && queries.TryGetTimestamp(0, out var t0) && queries.TryGetTimestamp(1, out var t1))
            {
                gpuTimes.Add((t1 - t0).TotalMilliseconds);
            }
        }
        device.WaitForIdle();
        gpuTimes.Sort();
        return gpuTimes.Count > 0 ? gpuTimes[gpuTimes.Count / 2] : double.NaN;
    }

    private static (double MedianMs, long BytesPerFrame) MeasureCpu(Picture picture, int threads)
    {
        var pixels = GC.AllocateArray<byte>(Width * Height * 4, pinned: true);
        var target = new BitmapSpan(pixels, new(Width, Height), Width * 4, BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedLinear);
        var renderer = new BitmapRenderer { MaxThreads = threads };
        var options = new RenderOptions { Background = Color.FromSrgb(20, 22, 28) };

        var times = new List<double>(64);
        long bytes = 0;
        const int warmup = 5, runs = 20;
        for (var i = 0; i < warmup + runs; i++)
        {
            var beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            var start = Stopwatch.GetTimestamp();
            renderer.Render(target, picture, options);
            var elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            var afterBytes = GC.GetAllocatedBytesForCurrentThread();
            if (i >= warmup)
            {
                times.Add(elapsed);
                bytes += afterBytes - beforeBytes;
            }
        }
        times.Sort();
        return (times[times.Count / 2], bytes / runs);
    }

    // 3D space benchmarks: 3072 x 2048, all cards turning, CPU and GPU apart.
    private static void RunSpaces()
    {
        SceneText.LoadFonts();
        using var builder = new TextLayoutBuilder(FontCollection.Empty);
        var titleStyle = new TextStyle(new Font(SceneText.Regular.Face, 24), Colors.White);
        var bodyStyle = new TextStyle(new Font(SceneText.Regular.Face, 15), Color.FromSrgb(235, 240, 250));
        var smallTitleStyle = new TextStyle(new Font(SceneText.Regular.Face, 15), Colors.White);
        var smallBodyStyle = new TextStyle(new Font(SceneText.Regular.Face, 11), Color.FromSrgb(225, 232, 245));

        var card600Title = builder.Clear().Append("Turning Space Card", titleStyle).Build(new() { MaxWidth = 540 });
        var card600Body = builder.Clear().Append(SceneText.CreateText(12, 60), bodyStyle).Build(new() { MaxWidth = 540 });
        var card200Title = builder.Clear().Append("Card", smallTitleStyle).Build(new() { MaxWidth = 172 });
        var card200Body = builder.Clear().Append(SceneText.CreateText(6, 22), smallBodyStyle).Build(new() { MaxWidth = 172 });

        var gradients600 = CreateCardGradients(10, 600, 400);
        var gradients200 = CreateCardGradients(100, 200, 150);

        (string Name, Action<PictureRecorder, double> Record)[] cases =
        [
            ("10 cards 600x400 crossing (3072x2048)", (rec, angle) => Record10CardsCrossing(rec, angle, card600Title, card600Body, gradients600)),
            ("10 cards 600x400 no contact (3072x2048)", (rec, angle) => Record10CardsNoContact(rec, angle, card600Title, card600Body, gradients600)),
            ("100 cards 200x150 no contact (3072x2048)", (rec, angle) => Record100CardsNoContact(rec, angle, card200Title, card200Body, gradients200)),
        ];

        Console.WriteLine("| Space case (3072x2048, all cards turning) | GPU wall (ms) | GPU time (ms) | GPU bytes/frame | CPU 1T (ms) | CPU 8T (ms) | CPU bytes/frame |");
        Console.WriteLine("|---|--:|--:|--:|--:|--:|--:|");

        using var manager = GraphicsManager.Create();
        using var device = GpuChoice.GetAdapter(manager).CreateDevice();

        foreach (var (name, record) in cases)
        {
            var (gpuWall, gpuTime, gpuBytes) = MeasureTurningSpaceGpu(device, record);
            var (cpu1, cpuBytes) = MeasureTurningSpaceCpu(record, threads: 1);
            var (cpu8, _) = MeasureTurningSpaceCpu(record, threads: 8);

            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"| {name} | {gpuWall:F3} | {gpuTime:F3} | {gpuBytes:N0} | {cpu1:F3} | {cpu8:F3} | {cpuBytes:N0} |"));
        }
    }

    private static LinearGradient[] CreateCardGradients(int count, double cardW, double cardH)
    {
        var result = new LinearGradient[count];
        for (var idx = 0; idx < count; idx++)
        {
            var c0 = Color.FromSrgb((byte)(40 + idx * 17 % 140), (byte)(70 + idx * 23 % 120), (byte)(120 + idx * 19 % 110));
            var c1 = Color.FromSrgb((byte)(20 + idx * 11 % 80), (byte)(40 + idx * 13 % 100), (byte)(80 + idx * 29 % 130));
            result[idx] = new LinearGradient(new(0, 0), new(cardW, cardH), [new(0, c0), new(1, c1)]);
        }
        return result;
    }

    private static void Record10CardsCrossing(PictureRecorder rec, double phase, TextLayout title, TextLayout body, LinearGradient[] gradients)
    {
        const double cardW = 600, cardH = 400;
        rec.Clear();
        using (rec.Space())
        {
            for (var i = 0; i < 10; i++)
            {
                var cx = 900 + (i % 5) * 320;
                var cy = 780 + (i / 5) * 480;
                var angleY = (i % 2 == 0 ? 0.65 : -0.65) + 0.15 * Math.Sin(phase + i * 0.4);
                var angleX = -0.18 + 0.12 * Math.Cos(phase + i * 0.3);
                var m = Matrix4x4F64.CreateTranslation(-cardW * 0.5, -cardH * 0.5, 0)
                    * Matrix4x4F64.CreateRotationY(angleY)
                    * Matrix4x4F64.CreateRotationX(angleX)
                    * Matrix4x4F64.CreatePerspective(1100)
                    * Matrix4x4F64.CreateTranslation(cx, cy, 0);
                DrawCard(rec, m, cardW, cardH, gradients[i], title, body);
            }
        }
    }

    private static void Record10CardsNoContact(PictureRecorder rec, double phase, TextLayout title, TextLayout body, LinearGradient[] gradients)
    {
        const double cardW = 600, cardH = 400;
        rec.Clear();
        using (rec.Space())
        {
            for (var i = 0; i < 10; i++)
            {
                var col = i % 5;
                var row = i / 5;
                var cx = 340 + col * 598;
                var cy = 540 + row * 960;
                var angleY = 0.32 + 0.12 * Math.Sin(phase + i * 0.4);
                var angleX = -0.12 + 0.08 * Math.Cos(phase + i * 0.3);
                var m = Matrix4x4F64.CreateTranslation(-cardW * 0.5, -cardH * 0.5, 0)
                    * Matrix4x4F64.CreateRotationY(angleY)
                    * Matrix4x4F64.CreateRotationX(angleX)
                    * Matrix4x4F64.CreatePerspective(1600)
                    * Matrix4x4F64.CreateTranslation(cx, cy, 0);
                DrawCard(rec, m, cardW, cardH, gradients[i], title, body);
            }
        }
    }

    private static void Record100CardsNoContact(PictureRecorder rec, double phase, TextLayout title, TextLayout body, LinearGradient[] gradients)
    {
        const double cardW = 200, cardH = 150;
        rec.Clear();
        using (rec.Space())
        {
            for (var i = 0; i < 100; i++)
            {
                var col = i % 10;
                var row = i / 10;
                var cx = 180 + col * 300;
                var cy = 124 + row * 200;
                var angleY = 0.28 + 0.14 * Math.Sin(phase + i * 0.2);
                var angleX = -0.10 + 0.08 * Math.Cos(phase + i * 0.17);
                var m = Matrix4x4F64.CreateTranslation(-cardW * 0.5, -cardH * 0.5, 0)
                    * Matrix4x4F64.CreateRotationY(angleY)
                    * Matrix4x4F64.CreateRotationX(angleX)
                    * Matrix4x4F64.CreatePerspective(1200)
                    * Matrix4x4F64.CreateTranslation(cx, cy, 0);
                DrawCard(rec, m, cardW, cardH, gradients[i], title, body);
            }
        }
    }

    private static void DrawCard(PictureRecorder rec, in Matrix4x4F64 m, double cardW, double cardH, LinearGradient gradient, TextLayout title, TextLayout body)
    {
        var rect = new RectF64(0, 0, cardW, cardH);
        using (rec.Plane(m))
        {
            rec.FillRoundedRect(new RoundedRectF64(rect, 12), gradient);
            rec.FillRoundedRect(new RoundedRectF64(new(12, 12, cardW - 12, 48), 6), Colors.White.WithAlpha(0.16));
            rec.StrokeRoundedRect(new RoundedRectF64(rect, 12), new Stroke(1.5), Colors.White.WithAlpha(0.3));
            title.Draw(rec, Matrix3x2F64.CreateTranslation(18, 18));
            body.Draw(rec, Matrix3x2F64.CreateTranslation(18, 60));
        }
    }

    private static (double WallMs, double GpuMs, long BytesPerFrame) MeasureTurningSpaceGpu(GraphicsDevice device, Action<PictureRecorder, double> record)
    {
        using var renderer = new VulkanRenderer(device);
        using var texture = device.CreateTexture(TextureDescription.Texture2D(SpaceWidth, SpaceHeight, 1, 1, PixelFormat.R8_G8_B8_A8_UNorm_SRgb, TextureUsage.RenderTarget));
        using var depth = device.CreateTexture(TextureDescription.Texture2D(SpaceWidth, SpaceHeight, 1, 1, PixelFormat.D32_Float_S8_UInt, TextureUsage.DepthStencil));
        using var fb = device.CreateFramebuffer(new FramebufferDescription(depth, texture));
        using var cmd = device.CreateCommandBuffer();
        using var queries = device.CreateTimestampQueryPool(2);
        var options = new RenderOptions { Background = Color.FromSrgb(20, 22, 28) };
        var rec = new PictureRecorder();

        var wallTimes = new List<double>(64);
        var gpuTimes = new List<double>(64);
        long bytes = 0;
        // Warm up one full 2*pi rotation cycle (~210 frames at 0.03 rad/frame) so all scale-step PlaneTargets and EdgeStore pages are pooled.
        const int warmup = 220, runs = 20;
        for (var i = 0; i < warmup + runs; i++)
        {
            var beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            var start = Stopwatch.GetTimestamp();
            record(rec, 0.1 + i * 0.03);
            cmd.Begin(CommandBufferBeginFlags.OneTime);
            cmd.WriteTimestamp(queries, 0, GraphicsPipelineStage.TopOfPipe);
            renderer.Render(cmd, fb, rec, options);
            cmd.WriteTimestamp(queries, 1, GraphicsPipelineStage.BottomOfPipe);
            cmd.End();
            device.Submit(cmd);
            device.WaitForIdle();
            var wall = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            cmd.Reset();
            var afterBytes = GC.GetAllocatedBytesForCurrentThread();

            if (i >= warmup)
            {
                wallTimes.Add(wall);
                bytes += afterBytes - beforeBytes;
                if (queries.TryGetTimestamp(0, out var t0) && queries.TryGetTimestamp(1, out var t1))
                {
                    gpuTimes.Add((t1 - t0).TotalMilliseconds);
                }
            }
        }
        device.WaitForIdle();
        wallTimes.Sort();
        gpuTimes.Sort();
        return (wallTimes[wallTimes.Count / 2], gpuTimes.Count > 0 ? gpuTimes[gpuTimes.Count / 2] : double.NaN, bytes / runs);
    }

    private static (double MedianMs, long BytesPerFrame) MeasureTurningSpaceCpu(Action<PictureRecorder, double> record, int threads)
    {
        var pixels = GC.AllocateArray<byte>(SpaceWidth * SpaceHeight * 4, pinned: true);
        var target = new BitmapSpan(pixels, new(SpaceWidth, SpaceHeight), SpaceWidth * 4, BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedLinear);
        var renderer = new BitmapRenderer { MaxThreads = threads };
        var options = new RenderOptions { Background = Color.FromSrgb(20, 22, 28) };
        var rec = new PictureRecorder();

        var times = new List<double>(32);
        long bytes = 0;
        // Warm up the exact 20-frame turning window before measuring it so all LightSurface capacity buckets stay within MaxIdleFrames (60).
        const int runs = 20;
        for (var i = 0; i < runs; i++)
        {
            record(rec, 0.1 + i * 0.03);
            renderer.Render(target, rec, options);
        }
        for (var i = 0; i < runs; i++)
        {
            var beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            var start = Stopwatch.GetTimestamp();
            record(rec, 0.1 + i * 0.03);
            renderer.Render(target, rec, options);
            var elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            var afterBytes = GC.GetAllocatedBytesForCurrentThread();
            times.Add(elapsed);
            bytes += afterBytes - beforeBytes;
        }
        times.Sort();
        return (times[times.Count / 2], bytes / runs);
    }

    private static void RunScaleStepsStudy()
    {
        SceneText.LoadFonts();
        using var builder = new TextLayoutBuilder(FontCollection.Empty);
        var titleStyle = new TextStyle(new Font(SceneText.Regular.Face, 24), Colors.White);
        var bodyStyle = new TextStyle(new Font(SceneText.Regular.Face, 15), Color.FromSrgb(235, 240, 250));
        var gradients600 = CreateCardGradients(10, 600, 400);

        using var manager = GraphicsManager.Create();
        using var device = GpuChoice.GetAdapter(manager).CreateDevice();

        Console.WriteLine("| Mode (10 cards 600x400 crossing, 3072x2048) | GPU wall med / max (ms) | GPU time med / max (ms) | CPU 1T med / max (ms) | CPU 8T med / max (ms) | Avg page px/frame |");
        Console.WriteLine("|---|--:|--:|--:|--:|--:|");

        var distinctTitles = new TextLayout[10];
        var distinctBodies = new TextLayout[10];
        for (var i = 0; i < 10; i++)
        {
            distinctTitles[i] = builder.Clear().Append($"Card {i + 1}: Perspective Plane", titleStyle).Build(new() { MaxWidth = 540 });
            distinctBodies[i] = builder.Clear().Append(SceneText.CreateText(12, 60), bodyStyle).Build(new() { MaxWidth = 540 });
        }

        // Warm up GPU P-state before timing any mode so clock ramp-up doesn't skew the first mode.
        WarmupCrossingGpu(device, distinctTitles, distinctBodies, gradients600);

        MeasureCrossingMode(device, "Automatic scale", null, distinctTitles, distinctBodies, gradients600);
        MeasureCrossingMode(device, "Explicit Scale = 1.5", 1.5, distinctTitles, distinctBodies, gradients600);
    }

    private static void WarmupCrossingGpu(GraphicsDevice device, TextLayout[] titles, TextLayout[] bodies, LinearGradient[] gradients)
    {
        using var renderer = new VulkanRenderer(device);
        using var texture = device.CreateTexture(TextureDescription.Texture2D(SpaceWidth, SpaceHeight, 1, 1, PixelFormat.R8_G8_B8_A8_UNorm_SRgb, TextureUsage.RenderTarget));
        using var depth = device.CreateTexture(TextureDescription.Texture2D(SpaceWidth, SpaceHeight, 1, 1, PixelFormat.D32_Float_S8_UInt, TextureUsage.DepthStencil));
        using var fb = device.CreateFramebuffer(new FramebufferDescription(depth, texture));
        using var cmd = device.CreateCommandBuffer();
        var options = new RenderOptions { Background = Color.FromSrgb(20, 22, 28) };
        var rec = new PictureRecorder();
        for (var f = 0; f < 40; f++)
        {
            rec.Clear();
            using (rec.Space())
            {
                for (var i = 0; i < 10; i++)
                {
                    var cx = 900 + (i % 5) * 320;
                    var cy = 780 + (i / 5) * 480;
                    var angleY = (i % 2 == 0 ? 0.65 : -0.65) + 0.15 * Math.Sin(0.1 + f * 0.03 + i * 0.4);
                    var angleX = -0.18 + 0.12 * Math.Cos(0.1 + f * 0.03 + i * 0.3);
                    var m = Matrix4x4F64.CreateTranslation(-300, -200, 0)
                        * Matrix4x4F64.CreateRotationY(angleY)
                        * Matrix4x4F64.CreateRotationX(angleX)
                        * Matrix4x4F64.CreatePerspective(1100)
                        * Matrix4x4F64.CreateTranslation(cx, cy, 0);
                    var rect = new RectF64(0, 0, 600, 400);
                    using (rec.Plane(m))
                    {
                        rec.FillRoundedRect(new RoundedRectF64(rect, 12), gradients[i]);
                        titles[i].Draw(rec, Matrix3x2F64.CreateTranslation(18, 18));
                        bodies[i].Draw(rec, Matrix3x2F64.CreateTranslation(18, 60));
                    }
                }
            }
            cmd.Begin(CommandBufferBeginFlags.OneTime);
            renderer.Render(cmd, fb, rec, options);
            cmd.End();
            device.Submit(cmd);
            device.WaitForIdle();
            cmd.Reset();
        }
    }

    private static void MeasureCrossingMode(GraphicsDevice device, string label, double? explicitScale, TextLayout[] titles, TextLayout[] bodies, LinearGradient[] gradients)
    {
        void Record(PictureRecorder rec, double phase)
        {
            const double cardW = 600, cardH = 400;
            rec.Clear();
            using (rec.Space())
            {
                for (var i = 0; i < 10; i++)
                {
                    var cx = 900 + (i % 5) * 320;
                    var cy = 780 + (i / 5) * 480;
                    var angleY = (i % 2 == 0 ? 0.65 : -0.65) + 0.15 * Math.Sin(phase + i * 0.4);
                    var angleX = -0.18 + 0.12 * Math.Cos(phase + i * 0.3);
                    var m = Matrix4x4F64.CreateTranslation(-cardW * 0.5, -cardH * 0.5, 0)
                        * Matrix4x4F64.CreateRotationY(angleY)
                        * Matrix4x4F64.CreateRotationX(angleX)
                        * Matrix4x4F64.CreatePerspective(1100)
                        * Matrix4x4F64.CreateTranslation(cx, cy, 0);
                    var rect = new RectF64(0, 0, cardW, cardH);
                    using (rec.Plane(m, new PlaneOptions { Scale = explicitScale }))
                    {
                        rec.FillRoundedRect(new RoundedRectF64(rect, 12), gradients[i]);
                        rec.FillRoundedRect(new RoundedRectF64(new(12, 12, cardW - 12, 48), 6), Colors.White.WithAlpha(0.16));
                        rec.StrokeRoundedRect(new RoundedRectF64(rect, 12), new Stroke(1.5), Colors.White.WithAlpha(0.3));
                        titles[i].Draw(rec, Matrix3x2F64.CreateTranslation(18, 18));
                        bodies[i].Draw(rec, Matrix3x2F64.CreateTranslation(18, 60));
                    }
                }
            }
        }

        // Compute average total page pixels and detect per-frame step changes across all 60 frames.
        long totalPagePixels = 0;
        const int totalFrames = 60;
        const int warmupFrames = 20;
        const int pixelFrames = totalFrames - warmupFrames;
        var frameStepChanged = new bool[totalFrames];
        var prevScales = new (double Sx, double Sy)[10];
        Span<PointF64> verts = stackalloc PointF64[PlaneMath.MaxClippedVertices];
        var fullTarget = new RectF64(0, 0, SpaceWidth, SpaceHeight);
        var planRec = new PictureRecorder();
        for (var f = 0; f < totalFrames; f++)
        {
            Record(planRec, 0.1 + f * 0.03);
            var content = planRec.Content;
            ref readonly var space = ref content.GetSpace(content.Commands[0]);
            var spaceContent = content.GetContent(content.GetSpaceLayer(space));
            var children = content.GetSpaceChildren(space);
            var changed = false;
            for (var i = 0; i < children.Length; i++)
            {
                ref readonly var plane = ref spaceContent.GetPlane(spaceContent.Commands[children[i].FirstCommand]);
                ref readonly var layer = ref spaceContent.GetPlaneLayer(plane);
                if (PlaneMath.TryPlanPage(layer.Bounds, layer.ClipReach, plane.Transform, plane.Options, fullTarget, PlaneMath.DefaultMaxSide, PlaneMath.MaxPagePixels, verts, out _, out var plan))
                {
                    if (f >= warmupFrames)
                    {
                        totalPagePixels += (long)plan.PageWidth * plan.PageHeight;
                    }
                    if (f > 0 && (plan.ScaleX != prevScales[i].Sx || plan.ScaleY != prevScales[i].Sy))
                    {
                        changed = true;
                    }
                    prevScales[i] = (plan.ScaleX, plan.ScaleY);
                }
            }
            frameStepChanged[f] = changed;
        }
        var avgPagePixels = totalPagePixels / pixelFrames;

        // GPU: 20 warmup + 40 measured frames (wide enough to cross step boundaries!).
        using var renderer = new VulkanRenderer(device);
        using var texture = device.CreateTexture(TextureDescription.Texture2D(SpaceWidth, SpaceHeight, 1, 1, PixelFormat.R8_G8_B8_A8_UNorm_SRgb, TextureUsage.RenderTarget));
        using var depth = device.CreateTexture(TextureDescription.Texture2D(SpaceWidth, SpaceHeight, 1, 1, PixelFormat.D32_Float_S8_UInt, TextureUsage.DepthStencil));
        using var fb = device.CreateFramebuffer(new FramebufferDescription(depth, texture));
        using var cmd = device.CreateCommandBuffer();
        using var queries = device.CreateTimestampQueryPool(2);
        var options = new RenderOptions { Background = Color.FromSrgb(20, 22, 28) };
        var rec = new PictureRecorder();

        var gpuWalls = new List<double>(pixelFrames);
        var gpuTimes = new List<double>(pixelFrames);
        var sameWalls = new List<double>(pixelFrames);
        var sameCpus = new List<double>(pixelFrames);
        var sameGpus = new List<double>(pixelFrames);
        var chgWalls = new List<double>(pixelFrames);
        var chgCpus = new List<double>(pixelFrames);
        var chgGpus = new List<double>(pixelFrames);
        int sameNewAtlas = 0, chgNewAtlas = 0, sameRestarts = 0, chgRestarts = 0;
        long sameNewEdges = 0, chgNewEdges = 0;
        int sameNewTiles = 0, chgNewTiles = 0;
        var prevAtlas = 0;
        var prevTiles = 0;
        for (var i = 0; i < totalFrames; i++)
        {
            var start = Stopwatch.GetTimestamp();
            Record(rec, 0.1 + i * 0.03);
            cmd.Begin(CommandBufferBeginFlags.OneTime);
            cmd.WriteTimestamp(queries, 0, GraphicsPipelineStage.TopOfPipe);
            renderer.Render(cmd, fb, rec, options);
            cmd.WriteTimestamp(queries, 1, GraphicsPipelineStage.BottomOfPipe);
            cmd.End();
            var renderCpu = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            device.Submit(cmd);
            device.WaitForIdle();
            var wall = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            cmd.Reset();
            var curAtlas = renderer.AtlasTaken;
            var curTiles = renderer.TileCount;
            var atlasDelta = curAtlas - prevAtlas;
            var tileDelta = curTiles - prevTiles;
            var restarted = renderer.IsAtlasFull || curAtlas < prevAtlas;
            if (i >= warmupFrames)
            {
                gpuWalls.Add(wall);
                var gpuMs = queries.TryGetTimestamp(0, out var t0) && queries.TryGetTimestamp(1, out var t1) ? (t1 - t0).TotalMilliseconds : 0;
                gpuTimes.Add(gpuMs);
                if (frameStepChanged[i])
                {
                    chgWalls.Add(wall);
                    chgCpus.Add(renderCpu);
                    chgGpus.Add(gpuMs);
                    if (atlasDelta > 0) chgNewAtlas += atlasDelta;
                    if (tileDelta > 0) chgNewTiles += tileDelta;
                    chgNewEdges += renderer.NewEdgeCount;
                    if (restarted) chgRestarts++;
                }
                else
                {
                    sameWalls.Add(wall);
                    sameCpus.Add(renderCpu);
                    sameGpus.Add(gpuMs);
                    if (atlasDelta > 0) sameNewAtlas += atlasDelta;
                    if (tileDelta > 0) sameNewTiles += tileDelta;
                    sameNewEdges += renderer.NewEdgeCount;
                    if (restarted) sameRestarts++;
                }
            }
            prevAtlas = curAtlas;
            prevTiles = curTiles;
        }
        device.WaitForIdle();

        var (cpu1Med, cpu1Max) = MeasureTurningSpaceCpuMedMax(Record, threads: 1);
        var (cpu8Med, cpu8Max) = MeasureTurningSpaceCpuMedMax(Record, threads: 8);

        gpuWalls.Sort();
        gpuTimes.Sort();
        sameWalls.Sort(); sameCpus.Sort(); sameGpus.Sort();
        chgWalls.Sort(); chgCpus.Sort(); chgGpus.Sort();
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"| {label} | {gpuWalls[gpuWalls.Count / 2]:F3} / {gpuWalls[^1]:F3} | {gpuTimes[gpuTimes.Count / 2]:F3} / {gpuTimes[^1]:F3} | {cpu1Med:F3} / {cpu1Max:F3} | {cpu8Med:F3} / {cpu8Max:F3} | {avgPagePixels:N0} |"));
        if (sameWalls.Count > 0)
        {
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"  same-step ({sameWalls.Count} f): wall med={sameWalls[sameWalls.Count / 2]:F3}, renderCPU med={sameCpus[sameCpus.Count / 2]:F3}, GPU med={sameGpus[sameGpus.Count / 2]:F3}, newAtlas={sameNewAtlas}, newTiles={sameNewTiles}, avgNewEdges={sameNewEdges / sameWalls.Count}, restarts={sameRestarts}, finalAtlas={prevAtlas}"));
        }
        if (chgWalls.Count > 0)
        {
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"  step-changed ({chgWalls.Count} f): wall med={chgWalls[chgWalls.Count / 2]:F3} max={chgWalls[^1]:F3}, renderCPU med={chgCpus[chgCpus.Count / 2]:F3}, GPU med={chgGpus[chgGpus.Count / 2]:F3}, newAtlas={chgNewAtlas}, newTiles={chgNewTiles}, avgNewEdges={chgNewEdges / chgWalls.Count}, restarts={chgRestarts}"));
        }
    }

    private static (double MedMs, double MaxMs) MeasureTurningSpaceCpuMedMax(Action<PictureRecorder, double> record, int threads)
    {
        var pixels = GC.AllocateArray<byte>(SpaceWidth * SpaceHeight * 4, pinned: true);
        var target = new BitmapSpan(pixels, new(SpaceWidth, SpaceHeight), SpaceWidth * 4, BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedLinear);
        var renderer = new BitmapRenderer { MaxThreads = threads };
        var options = new RenderOptions { Background = Color.FromSrgb(20, 22, 28) };
        var rec = new PictureRecorder();

        var times = new List<double>(20);
        for (var i = 0; i < 25; i++)
        {
            var start = Stopwatch.GetTimestamp();
            record(rec, 0.1 + i * 0.03);
            renderer.Render(target, rec, options);
            var elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            if (i >= 5)
            {
                times.Add(elapsed);
            }
        }
        times.Sort();
        return (times[times.Count / 2], times[^1]);
    }
}
