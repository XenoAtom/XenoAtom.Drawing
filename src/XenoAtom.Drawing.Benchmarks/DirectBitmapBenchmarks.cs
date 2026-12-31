// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace XenoAtom.Drawing.Benchmarks;

/// <summary>
/// Compares default copied <see cref="WritableBitmap"/> rendering with <see cref="BitmapRenderer.ReadsWritableBitmapsDirectly"/>
/// at 1920 x 1080 and 3840 x 2160, for both a small dirty-rect update and a full-frame update.
/// </summary>
[MemoryDiagnoser]
public class DirectBitmapBenchmarks
{
    private WritableBitmap _source = null!;
    private byte[] _targetPixels = [];
    private Picture _picture = null!;
    private BitmapRenderer _copyRenderer = null!;
    private BitmapRenderer _directRenderer = null!;
    private RenderOptions _options;
    private byte _tick;

    [Params("1080p", "2160p")]
    public string Resolution { get; set; } = "1080p";

    [GlobalSetup]
    public void Setup()
    {
        var size = Resolution == "2160p" ? new Size32(3840, 2160) : new Size32(1920, 1080);
        _source = new WritableBitmap(size, BitmapFormat.Bgra8Srgb, BitmapAlpha.Opaque);
        _targetPixels = new byte[size.Width * size.Height * 4];
        using (var writer = _source.LockWrite())
        {
            for (var y = 0; y < size.Height; y++)
            {
                writer.GetRow(y).Fill((byte)(y & 0xFF));
            }
        }

        var recorder = new PictureRecorder();
        recorder.DrawImage(_source, new RectF64(0, 0, size.Width, size.Height), new ImageOptions { Filter = ImageFilter.Nearest });
        _picture = recorder.Finish();
        _options = new RenderOptions { Background = Colors.Black };

        _copyRenderer = new BitmapRenderer { CollectsStatistics = true };
        _directRenderer = new BitmapRenderer { ReadsWritableBitmapsDirectly = true, CollectsStatistics = true };

        // Warm up both renderers so caches and thread pools are initialized.
        var target = new BitmapSpan(size, BitmapFormat.Bgra8Srgb, BitmapAlpha.Opaque, _targetPixels);
        _copyRenderer.Render(target, _picture, _options);
        _directRenderer.Render(target, _picture, _options);
    }

    [Benchmark]
    public long Copy_SmallChange()
    {
        WriteSmallChange();
        var target = new BitmapSpan(_source.Size, BitmapFormat.Bgra8Srgb, BitmapAlpha.Opaque, _targetPixels);
        _copyRenderer.Render(target, _picture, _options);
        return _copyRenderer.LastStatistics!.Value.ImageCache.Bytes;
    }

    [Benchmark]
    public long Direct_SmallChange()
    {
        WriteSmallChange();
        var target = new BitmapSpan(_source.Size, BitmapFormat.Bgra8Srgb, BitmapAlpha.Opaque, _targetPixels);
        _directRenderer.Render(target, _picture, _options);
        return _directRenderer.LastStatistics!.Value.ImageCache.Bytes;
    }

    [Benchmark]
    public long Copy_FullChange()
    {
        WriteFullChange();
        var target = new BitmapSpan(_source.Size, BitmapFormat.Bgra8Srgb, BitmapAlpha.Opaque, _targetPixels);
        _copyRenderer.Render(target, _picture, _options);
        return _copyRenderer.LastStatistics!.Value.ImageCache.Bytes;
    }

    [Benchmark]
    public long Direct_FullChange()
    {
        WriteFullChange();
        var target = new BitmapSpan(_source.Size, BitmapFormat.Bgra8Srgb, BitmapAlpha.Opaque, _targetPixels);
        _directRenderer.Render(target, _picture, _options);
        return _directRenderer.LastStatistics!.Value.ImageCache.Bytes;
    }

    private void WriteSmallChange()
    {
        var value = ++_tick;
        using var writer = _source.LockWrite(new Rect32(16, 16, 80, 48));
        for (var y = 0; y < writer.Area.Height; y++)
        {
            writer.GetRow(y).Fill(value);
        }
    }

    private void WriteFullChange()
    {
        var value = ++_tick;
        using var writer = _source.LockWrite();
        for (var y = 0; y < writer.Area.Height; y++)
        {
            writer.GetRow(y)[0] = value;
        }
    }
}
