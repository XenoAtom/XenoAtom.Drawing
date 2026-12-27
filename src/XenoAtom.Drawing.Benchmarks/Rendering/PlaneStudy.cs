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

    public static void Run()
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
}
