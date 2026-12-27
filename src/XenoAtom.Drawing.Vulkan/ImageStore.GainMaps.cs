// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using XenoAtom.Drawing.Helpers;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan;

internal sealed partial class ImageStore
{
    // Unifies gain-map application and HDR bitmap highlight roll-off over the same page, texture, window and strip lifecycle.
    private readonly struct AppliedSource
    {
        public readonly GainMapImage? GainMap;
        public readonly Bitmap BaseBitmap;
        public readonly double KeyValue;

        public AppliedSource(ImageSource source, double keyValue)
        {
            KeyValue = keyValue;
            if (source is GainMapImage gainMap)
            {
                GainMap = gainMap;
                BaseBitmap = gainMap.Base;
            }
            else
            {
                BaseBitmap = (Bitmap)source;
            }
        }

        public bool IsRollOff => GainMap is null;

        public long KeyBits => BitConverter.DoubleToInt64Bits(KeyValue);

        public int MapSlots(int levels) => IsRollOff ? 0 : levels;

        public GainMapWriter.Batch Begin(GainMapWriter writer, ImageTexture target)
            => IsRollOff ? writer.BeginRollOff(target) : writer.Begin(target);
    }

    private void UpdateApplied(ImageCache cache, int index)
    {
        var entry = cache[index];
        if (entry.Page is not { } page || !entry.Source.TryGetTarget(out var source))
        {
            return;
        }

        var applied = new AppliedSource(source, entry.GainMapWeight);
        var keyBits = applied.KeyBits;

        // If the current texture already matches this weight/headroom, do nothing and let owned sources age out naturally.
        if (page.Texture is { } current && current.Revision == keyBits)
        {
            page.DisposeFreeTextures(current);
            return;
        }

        foreach (var existing in page.Textures)
        {
            if (existing.Revision == keyBits)
            {
                page.Texture = existing;
                page.DisposeFreeTextures(existing);
                return;
            }
        }

        var next = GetFreeTexture(page);
        page.DisposeFreeTextures(next);
        if (next is null && !TryCreateTexture(page, out next))
        {
            cache.Fail(page);
            return;
        }

        var sources = GetOrCreateSources(page, cache.TopFrame, applied.MapSlots(page.Levels));
        if (!TryEnsureWholeBaseTexture(sources, applied.BaseBitmap, page.Levels, out var baseTex))
        {
            cache.Fail(page);
            return;
        }

        if (!TryDispatchWholeApplied(sources, applied, baseTex, next))
        {
            cache.Fail(page);
            return;
        }

        next.Revision = keyBits;
        page.Texture = next;
    }

    private void UpdateLargeApplied(ImageCache cache, LargeImage image, ImageSource source)
    {
        if (image.WholeIndex >= 0)
        {
            cache[image.WholeIndex].GainMapWeight = image.GainMapWeight;
            UpdateApplied(cache, image.WholeIndex);
        }

        var applied = new AppliedSource(source, image.GainMapWeight);
        var keyBits = applied.KeyBits;
        for (var i = image.Pages.Count - 1; i >= 0; i--)
        {
            var page = image.Pages[i];
            if (!cache.IsInFrame(page))
            {
                continue;
            }
            var window = page.Window!;
            var texture = page.Texture;
            if (texture is not null && texture.Revision == keyBits && window.GetAreaToWrite(texture.WrittenArea) == texture.WrittenArea)
            {
                page.DisposeFreeTextures(texture);
                continue;
            }

            // Same weight/headroom: keep the texture in place and write only newly exposed scroll strips.
            // Different value: pick a free texture so recordings referencing the old headroom stay intact.
            if (texture is null || texture.Revision != keyBits)
            {
                texture = GetFreeTexture(page);
                page.DisposeFreeTextures(texture);
                if (texture is null && !TryCreateLargeTexture(cache, page, out texture))
                {
                    continue;
                }
            }

            var old = texture.Revision == keyBits ? texture.WrittenArea : default;
            var area = window.GetAreaToWrite(old);
            if (!TryWriteAppliedWindow(cache, page, applied, texture, window, area, old))
            {
                cache.Fail(page);
                continue;
            }
            texture.Revision = keyBits;
            texture.WrittenArea = area;
            page.Texture = texture;
        }
    }

    private bool TryDispatchWholeApplied(GainMapPageSources sources, in AppliedSource applied, ImageTexture baseTex, ImageTexture target)
    {
        try
        {
            var writer = _gainMapWriter ??= new(_device, GainMapPipelines);
            var template = applied.GainMap is { } gm ? GainMapWriter.CreateJobTemplate(gm, applied.KeyValue, baseTextureIsEncoded: !baseTex.IsFloat) : default;
            var rollOff = applied.IsRollOff ? GainMapFormula.GetRollOffParameters(applied.KeyValue, applied.BaseBitmap.PeakLuminance!.Value) : default;
            var batch = applied.Begin(writer, target);
            try
            {
                if (!TryDispatchLevels(sources, applied, smallCopy: null, baseTex, template, rollOff, applied.BaseBitmap.IsOpaque ? 1u : 0u, target, ref batch))
                {
                    return false;
                }
                batch.Submit();
                return true;
            }
            finally
            {
                batch.Dispose();
            }
        }
        catch (GraphicsException ex) when (ex is not GraphicsDeviceLostException)
        {
            return false;
        }
    }

    private bool TryWriteAppliedWindow(ImageCache cache, ImagePage page, in AppliedSource applied, ImageTexture target, ImageWindow window, Rect32 area, Rect32 old)
    {
        var sources = GetOrCreateSources(page, cache.TopFrame, applied.MapSlots(page.Levels));
        if (!TryEnsureWindowBaseTexture(sources, applied.BaseBitmap, target, window, area, out var baseTex))
        {
            return false;
        }

        try
        {
            var writer = _gainMapWriter ??= new(_device, GainMapPipelines);
            var template = applied.GainMap is { } gm
                ? GainMapWriter.CreateJobTemplate(gm, applied.KeyValue, baseTextureIsEncoded: !baseTex.IsFloat)
                : default;
            var rollOff = applied.IsRollOff ? GainMapFormula.GetRollOffParameters(applied.KeyValue, applied.BaseBitmap.PeakLuminance!.Value) : default;
            var rollOffFlags = applied.BaseBitmap.IsOpaque ? 1u : 0u;

            var batch = applied.Begin(writer, target);
            try
            {
                if (window.IsSmallCopy)
                {
                    if (!TryDispatchLevels(sources, applied, window, baseTex, template, rollOff, rollOffFlags, target, ref batch))
                    {
                        return false;
                    }
                }
                else if (window.IsCrop)
                {
                    if (!TryDispatchCrop(sources, applied, window, baseTex, template, rollOff, rollOffFlags, target.Size, ref batch))
                    {
                        return false;
                    }
                }
                else
                {
                    Span<Rect32> strips = stackalloc Rect32[4];
                    var stripCount = GetUncoveredStrips(area, old, strips);
                    for (var s = 0; s < stripCount; s++)
                    {
                        if (!TryDispatchWindowStrip(sources, applied, window, baseTex, template, rollOff, rollOffFlags, target.Levels, strips[s], ref batch))
                        {
                            return false;
                        }
                    }
                }
                batch.Submit();
                return true;
            }
            finally
            {
                batch.Dispose();
            }
        }
        catch (GraphicsException ex) when (ex is not GraphicsDeviceLostException)
        {
            return false;
        }
    }

    private bool TryDispatchLevels(
        GainMapPageSources sources,
        in AppliedSource applied,
        ImageWindow? smallCopy,
        ImageTexture baseTex,
        in GpuGainMapJob template,
        Vector4 rollOff,
        uint rollOffFlags,
        ImageTexture target,
        ref GainMapWriter.Batch batch)
    {
        var levelCount = target.Levels;
        if (applied.GainMap is { } gainMap)
        {
            var baseSize = gainMap.Base.Size;
            var mapSize = gainMap.GainMap.Size;
            Span<Size32> mipSizes = stackalloc Size32[levelCount];
            Span<GainMapMapping> mappings = stackalloc GainMapMapping[levelCount];
            Span<Rect32> mapBounds = stackalloc Rect32[levelCount];
            for (var i = 0; i < levelCount; i++)
            {
                mipSizes[i] = GetMipSize(target.Size, i);
                mappings[i] = smallCopy is { } window
                    ? GainMapMapping.ForSmallCopy(baseSize, mapSize, window.Level, i, target.Size, mipSizes[i], gainMap.MapLevelOffset)
                    : GainMapMapping.ForWholeLevel(baseSize, mapSize, i, mipSizes[i], gainMap.MapLevelOffset);
                mapBounds[i] = mappings[i].GetMapBounds(mipSizes[i]);
            }
            if (!TryEnsureBatchLevelMaps(sources, gainMap.GainMap, mappings, mapBounds))
            {
                return false;
            }
            for (var i = 0; i < levelCount; i++)
            {
                var job = CreateLevelJob(template, mappings[i], Point32.Zero, Point32.Zero, mipSizes[i], new(mapBounds[i].Left, mapBounds[i].Top));
                batch.Dispatch(job, i, baseTex, i, sources.Maps[i]!, mipSizes[i]);
            }
        }
        else
        {
            for (var i = 0; i < levelCount; i++)
            {
                var mipSize = GetMipSize(target.Size, i);
                var job = new GpuRollOffJob { RollOff = rollOff, AreaSize = GpuImage.Pack(mipSize.Width, mipSize.Height), Flags = rollOffFlags };
                batch.DispatchRollOff(job, i, baseTex, i, mipSize);
            }
        }
        return true;
    }

    private bool TryDispatchCrop(
        GainMapPageSources sources,
        in AppliedSource applied,
        ImageWindow window,
        ImageTexture baseTex,
        in GpuGainMapJob template,
        Vector4 rollOff,
        uint rollOffFlags,
        Size32 targetSize,
        ref GainMapWriter.Batch batch)
    {
        if (applied.GainMap is { } gainMap)
        {
            var baseSize = gainMap.Base.Size;
            var mapSize = gainMap.GainMap.Size;
            var mapping = GainMapMapping.ForWindow(baseSize, mapSize, window.Level, new(window.Area.Left, window.Area.Top), gainMap.MapLevelOffset);
            var mapBounds = mapping.GetMapBounds(targetSize);
            var sourceClip = GetStrictMapCrop(window.Area, baseSize, mapSize);
            if (!TryEnsureLevelMap(sources, 0, gainMap.GainMap, mapping.MapLevel, mapBounds, sourceClip, out var rawMap))
            {
                return false;
            }
            var job = CreateLevelJob(template, mapping, Point32.Zero, Point32.Zero, targetSize, new(mapBounds.Left, mapBounds.Top));
            batch.Dispatch(job, 0, baseTex, 0, rawMap, targetSize);
        }
        else
        {
            var job = new GpuRollOffJob { RollOff = rollOff, AreaSize = GpuImage.Pack(targetSize.Width, targetSize.Height), Flags = rollOffFlags };
            batch.DispatchRollOff(job, 0, baseTex, 0, targetSize);
        }
        return true;
    }

    private bool TryDispatchWindowStrip(
        GainMapPageSources sources,
        in AppliedSource applied,
        ImageWindow window,
        ImageTexture baseTex,
        in GpuGainMapJob template,
        Vector4 rollOff,
        uint rollOffFlags,
        int levels,
        Rect32 strip,
        ref GainMapWriter.Batch batch)
    {
        for (var i = 0; i < levels; i++)
        {
            var imgLevel = window.Level + i;
            var stripSize = ImageReducer.GetPixels(strip, imgLevel).Size;
            var localOrigin = new Point32((strip.Left - window.Area.Left) >> imgLevel, (strip.Top - window.Area.Top) >> imgLevel);
            if (applied.GainMap is { } gainMap)
            {
                var baseSize = gainMap.Base.Size;
                var mapSize = gainMap.GainMap.Size;
                var windowBaseSize = ImageReducer.GetPixels(window.Area, imgLevel).Size;
                var windowMapping = GainMapMapping.ForWindow(baseSize, mapSize, imgLevel, new(window.Area.Left, window.Area.Top), gainMap.MapLevelOffset);
                var windowMapBounds = windowMapping.GetMapBounds(windowBaseSize);
                if (!TryEnsureLevelMap(sources, i, gainMap.GainMap, windowMapping.MapLevel, windowMapBounds, default, out var rawMap))
                {
                    return false;
                }
                var stripMapping = GainMapMapping.ForWindow(baseSize, mapSize, imgLevel, new(strip.Left, strip.Top), gainMap.MapLevelOffset);
                var job = CreateLevelJob(template, stripMapping, localOrigin, localOrigin, stripSize, new(windowMapBounds.Left, windowMapBounds.Top));
                batch.Dispatch(job, i, baseTex, i, rawMap, stripSize);
            }
            else
            {
                var packedOrigin = GpuImage.Pack(localOrigin.X, localOrigin.Y);
                var job = new GpuRollOffJob
                {
                    RollOff = rollOff,
                    TargetOrigin = packedOrigin,
                    AreaSize = GpuImage.Pack(stripSize.Width, stripSize.Height),
                    BaseLocalOrigin = packedOrigin,
                    Flags = rollOffFlags,
                };
                batch.DispatchRollOff(job, i, baseTex, i, stripSize);
            }
        }
        return true;
    }

    // Collects the up to four non-empty strips of area not covered by old (or area alone when old is empty).
    private static int GetUncoveredStrips(Rect32 area, Rect32 old, Span<Rect32> strips)
    {
        if (old.IsEmpty)
        {
            if (area.IsEmpty)
            {
                return 0;
            }
            strips[0] = area;
            return 1;
        }
        if (area == old)
        {
            return 0;
        }
        var count = 0;
        Add(new(area.Left, area.Top, area.Right, old.Top), strips, ref count);
        Add(new(area.Left, old.Top, old.Left, old.Bottom), strips, ref count);
        Add(new(old.Right, old.Top, area.Right, old.Bottom), strips, ref count);
        Add(new(area.Left, old.Bottom, area.Right, area.Bottom), strips, ref count);
        return count;

        static void Add(Rect32 strip, Span<Rect32> dst, ref int count)
        {
            if (!strip.IsEmpty)
            {
                dst[count++] = strip;
            }
        }
    }

    private static GainMapPageSources GetOrCreateSources(ImagePage page, long frame, int mapSlots)
    {
        var sources = page.GainMapSources ??= new(mapSlots);
        sources.LastWeightChangeFrame = frame;
        return sources;
    }

    private bool TryEnsureWholeBaseTexture(GainMapPageSources sources, Bitmap baseBitmap, int levels, [NotNullWhen(true)] out ImageTexture? baseTex)
    {
        baseTex = sources.BaseTexture;
        if (baseTex is not null && !baseTex.WrittenArea.IsEmpty)
        {
            return true;
        }
        try
        {
            if (baseTex is null)
            {
                // Translucent bases use 16-bit float so 8-bit premultiplied values are never quantized before gain.
                var isFloat = baseBitmap.Format.NeedsFloat || !baseBitmap.IsOpaque;
                baseTex = new ImageTexture(_device, baseBitmap.Size, levels, isFloat);
                sources.BaseTexture = baseTex;
                TextureCreated?.Invoke(baseTex);
            }
            var fullArea = new Rect32(Point32.Zero, baseBitmap.Size);
            _writer.Write(baseTex, baseBitmap.Pixels, baseBitmap.Size, baseBitmap.Format, baseBitmap.Alpha, fullArea, Point32.Zero, levels);
            baseTex.WrittenArea = fullArea;
            return true;
        }
        catch (GraphicsException ex) when (ex is not GraphicsDeviceLostException)
        {
            baseTex = null;
            return false;
        }
    }

    private bool TryEnsureWindowBaseTexture(GainMapPageSources sources, Bitmap baseBitmap, ImageTexture target, ImageWindow window, Rect32 area, [NotNullWhen(true)] out ImageTexture? baseTex)
    {
        baseTex = sources.BaseTexture;
        try
        {
            if (baseTex is null)
            {
                var isFloat = baseBitmap.Format.NeedsFloat || !baseBitmap.IsOpaque;
                baseTex = new ImageTexture(_device, target.Size, target.Levels, isFloat);
                sources.BaseTexture = baseTex;
                TextureCreated?.Invoke(baseTex);
            }

            var baseOld = baseTex.WrittenArea;
            if (!baseOld.Contains(area))
            {
                if (window.IsSmallCopy || window.IsCrop || baseOld.IsEmpty)
                {
                    WriteArea(baseTex, window, baseBitmap.Pixels, baseBitmap.Format, baseBitmap.Alpha, area);
                    baseTex.WrittenArea = area;
                }
                else
                {
                    var baseTarget = Rect32.Union(baseOld, area);
                    Span<Rect32> strips = stackalloc Rect32[4];
                    var stripCount = GetUncoveredStrips(baseTarget, baseOld, strips);
                    for (var s = 0; s < stripCount; s++)
                    {
                        WriteArea(baseTex, window, baseBitmap.Pixels, baseBitmap.Format, baseBitmap.Alpha, strips[s]);
                    }
                    baseTex.WrittenArea = baseTarget;
                }
            }
            return true;
        }
        catch (GraphicsException ex) when (ex is not GraphicsDeviceLostException)
        {
            baseTex = null;
            return false;
        }
    }

    // Computes all missing whole-map levels in a single multi-threaded ImageReducer.ReduceRaw pass,
    // avoiding repeated full-image scans when uploading a whole photo or small-copy mip chain.
    private bool TryEnsureBatchLevelMaps(GainMapPageSources sources, Bitmap mapBitmap, ReadOnlySpan<GainMapMapping> mappings, ReadOnlySpan<Rect32> bounds)
    {
        var count = mappings.Length;
        var minReduced = int.MaxValue;
        var maxReduced = -1;
        var anyMissing = false;
        for (var i = 0; i < count; i++)
        {
            var existing = sources.Maps[i];
            var mapLevel = mappings[i].MapLevel;
            var mapBounds = bounds[i];
            if (existing is not null && existing.MapLevel == mapLevel && existing.WrittenArea == mapBounds)
            {
                continue;
            }
            anyMissing = true;
            if (mapLevel >= 1 && mapBounds == new Rect32(Point32.Zero, mappings[i].MapLevelSize))
            {
                minReduced = Math.Min(minReduced, mapLevel);
                maxReduced = Math.Max(maxReduced, mapLevel);
            }
        }
        if (!anyMissing)
        {
            return true;
        }

        var fullArea = new Rect32(Point32.Zero, mapBitmap.Size);
        var bpp = mapBitmap.Format.BytesPerPixel;
        using var reduced = minReduced <= maxReduced
            ? new PooledBuffer<byte>(checked((int)ImageReducer.GetRawLength(mapBitmap.Format, fullArea, minReduced, maxReduced - minReduced + 1)))
            : default;
        if (minReduced <= maxReduced)
        {
            Reducer.ReduceRaw(mapBitmap.Pixels, mapBitmap.Size, mapBitmap.Format, fullArea, minReduced, maxReduced - minReduced + 1, reduced.Span);
        }

        for (var i = 0; i < count; i++)
        {
            var existing = sources.Maps[i];
            var mapLevel = mappings[i].MapLevel;
            var mapBounds = bounds[i];
            if (existing is not null && existing.MapLevel == mapLevel && existing.WrittenArea == mapBounds)
            {
                continue;
            }
            if (mapLevel >= 1 && mapBounds == new Rect32(Point32.Zero, mappings[i].MapLevelSize))
            {
                if (!TryUploadRawMap(sources, i, mapBitmap, mapLevel, mapBounds,
                    reduced.Span.Slice(checked((int)ImageReducer.GetRawLength(mapBitmap.Format, fullArea, minReduced, mapLevel - minReduced)), checked(mapBounds.Width * mapBounds.Height * bpp))))
                {
                    return false;
                }
            }
            else if (!TryEnsureLevelMap(sources, i, mapBitmap, mapLevel, mapBounds, default, out _))
            {
                return false;
            }
        }
        return true;
    }

    private bool TryUploadRawMap(GainMapPageSources sources, int slot, Bitmap mapBitmap, int mapLevel, Rect32 mapBounds, ReadOnlySpan<byte> data)
    {
        try
        {
            var rawMap = sources.Maps[slot];
            if (rawMap is null || rawMap.Size != mapBounds.Size)
            {
                sources.Maps[slot] = null;
                rawMap?.Dispose();
                rawMap = new RawMapTexture(_device, mapBounds.Size, mapBitmap.Format == BitmapFormat.Gray8Srgb);
                sources.Maps[slot] = rawMap;
            }
            _device.UpdateTexture<byte>(rawMap.Texture, data, 0, 0, 0, (uint)mapBounds.Width, (uint)mapBounds.Height, 1, 0, 0);
            rawMap.MapLevel = mapLevel;
            rawMap.WrittenArea = mapBounds;
            return true;
        }
        catch (GraphicsException ex) when (ex is not GraphicsDeviceLostException)
        {
            return false;
        }
    }

    private bool TryEnsureLevelMap(GainMapPageSources sources, int slot, Bitmap mapBitmap, int mapLevel, Rect32 mapBounds, Rect32 sourceClip, [NotNullWhen(true)] out RawMapTexture? rawMap)
    {
        rawMap = sources.Maps[slot];
        if (rawMap is not null && rawMap.MapLevel == mapLevel && rawMap.WrittenArea == mapBounds)
        {
            return true;
        }

        var fullArea = new Rect32(Point32.Zero, mapBitmap.Size);
        if (sourceClip.IsEmpty && mapLevel == 0 && mapBounds == fullArea)
        {
            if (!TryUploadRawMap(sources, slot, mapBitmap, 0, mapBounds, mapBitmap.Pixels))
            {
                rawMap = null;
                return false;
            }
            rawMap = sources.Maps[slot]!;
            return true;
        }

        var bpp = mapBitmap.Format.BytesPerPixel;
        using var buffer = new PooledBuffer<byte>(checked(mapBounds.Width * mapBounds.Height * bpp));
        if (sourceClip.IsEmpty && mapLevel >= 1)
        {
            var area = new Rect32(
                mapBounds.Left << mapLevel,
                mapBounds.Top << mapLevel,
                (int)Math.Min((long)mapBounds.Right << mapLevel, mapBitmap.Size.Width),
                (int)Math.Min((long)mapBounds.Bottom << mapLevel, mapBitmap.Size.Height));
            Reducer.ReduceRaw(mapBitmap.Pixels, mapBitmap.Size, mapBitmap.Format, area, mapLevel, count: 1, buffer.Span);
        }
        else
        {
            GainMapKernels.ReduceRawRegion(mapBitmap.Pixels, mapBitmap.Size, mapBitmap.Format, mapLevel, mapBounds, buffer.Span, sourceClip);
        }
        if (!TryUploadRawMap(sources, slot, mapBitmap, mapLevel, mapBounds, buffer.Span))
        {
            rawMap = null;
            return false;
        }
        rawMap = sources.Maps[slot]!;
        return true;
    }

    private static GpuGainMapJob CreateLevelJob(
        in GpuGainMapJob template,
        in GainMapMapping mapping,
        Point32 targetOrigin,
        Point32 baseLocalOrigin,
        Size32 areaSize,
        Point32 mapTextureOrigin)
    {
        var job = template;
        job.MapCoords = new Vector4(mapping.OriginX, mapping.OriginY, mapping.ScaleX, mapping.ScaleY);
        job.TargetOrigin = GpuImage.Pack(targetOrigin.X, targetOrigin.Y);
        job.AreaSize = GpuImage.Pack(areaSize.Width, areaSize.Height);
        job.BaseLocalOrigin = GpuImage.Pack(baseLocalOrigin.X, baseLocalOrigin.Y);
        job.MapOriginX = mapTextureOrigin.X;
        job.MapOriginY = mapTextureOrigin.Y;
        job.MapFullWidth = mapping.MapLevelSize.Width;
        job.MapFullHeight = mapping.MapLevelSize.Height;
        return job;
    }

    private static Rect32 GetStrictMapCrop(Rect32 baseArea, Size32 baseSize, Size32 mapSize)
    {
        var left = (int)((long)baseArea.Left * mapSize.Width / baseSize.Width);
        var top = (int)((long)baseArea.Top * mapSize.Height / baseSize.Height);
        var right = Math.Clamp((int)(((long)baseArea.Right * mapSize.Width + baseSize.Width - 1) / baseSize.Width), left + 1, mapSize.Width);
        var bottom = Math.Clamp((int)(((long)baseArea.Bottom * mapSize.Height + baseSize.Height - 1) / baseSize.Height), top + 1, mapSize.Height);
        return new(left, top, right, bottom);
    }

    private static Size32 GetMipSize(Size32 size, int level)
        => new(Math.Max(1, size.Width >> level), Math.Max(1, size.Height >> level));
}
