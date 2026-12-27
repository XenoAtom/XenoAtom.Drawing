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
    private void UpdateGainMap(ImageCache cache, int index)
    {
        var entry = cache[index];
        if (entry.Page is not { } page || !entry.Source.TryGetTarget(out var source) || source is not GainMapImage gainMap)
        {
            return;
        }

        var weight = entry.GainMapWeight;
        var weightBits = BitConverter.DoubleToInt64Bits(weight);

        // If the current texture already has this weight, do nothing and let owned sources age out naturally.
        if (page.Texture is { } current && current.Revision == weightBits)
        {
            page.DisposeFreeTextures(current);
            return;
        }

        // Reuse an existing texture in the page if it already holds this exact weight.
        foreach (var existing in page.Textures)
        {
            if (existing.Revision == weightBits)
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

        var sources = GetOrCreateSources(page, cache.TopFrame);
        if (!TryEnsureWholeBaseTexture(sources, gainMap.Base, page.Levels, out var baseTex))
        {
            cache.Fail(page);
            return;
        }

        try
        {
            var writer = _gainMapWriter ??= new(_device, GainMapPipelines);
            var template = GainMapWriter.CreateJobTemplate(gainMap, weight, baseTextureIsEncoded: !baseTex.IsFloat);
            var baseSize = gainMap.Base.Size;
            var mapSize = gainMap.GainMap.Size;
            var levelCount = page.Levels;
            Span<Size32> baseSizes = stackalloc Size32[levelCount];
            Span<GainMapMapping> mappings = stackalloc GainMapMapping[levelCount];
            Span<Rect32> mapBounds = stackalloc Rect32[levelCount];
            for (var level = 0; level < levelCount; level++)
            {
                baseSizes[level] = GetMipSize(baseSize, level);
                mappings[level] = GainMapMapping.ForWholeLevel(baseSize, mapSize, level, baseSizes[level], gainMap.MapLevelOffset);
                mapBounds[level] = mappings[level].GetMapBounds(baseSizes[level]);
            }
            if (!TryEnsureBatchLevelMaps(sources, gainMap.GainMap, mappings, mapBounds))
            {
                cache.Fail(page);
                return;
            }
            var batch = writer.Begin(next);
            try
            {
                for (var level = 0; level < levelCount; level++)
                {
                    var job = CreateLevelJob(template, mappings[level], Point32.Zero, Point32.Zero, baseSizes[level], new(mapBounds[level].Left, mapBounds[level].Top));
                    batch.Dispatch(job, level, baseTex, level, sources.Maps[level]!, baseSizes[level]);
                }
                batch.Submit();
            }
            finally
            {
                batch.Dispose();
            }
        }
        catch (GraphicsException ex) when (ex is not GraphicsDeviceLostException)
        {
            cache.Fail(page);
            return;
        }

        next.Revision = weightBits;
        page.Texture = next;
    }

    private void UpdateLargeGainMap(ImageCache cache, LargeImage image, GainMapImage gainMap)
    {
        if (image.WholeIndex >= 0)
        {
            cache[image.WholeIndex].GainMapWeight = image.GainMapWeight;
            UpdateGainMap(cache, image.WholeIndex);
        }

        var weight = image.GainMapWeight;
        var weightBits = BitConverter.DoubleToInt64Bits(weight);
        for (var i = image.Pages.Count - 1; i >= 0; i--)
        {
            var page = image.Pages[i];
            if (!cache.IsInFrame(page))
            {
                continue;
            }
            var window = page.Window!;
            var texture = page.Texture;
            if (texture is not null && texture.Revision == weightBits && window.GetAreaToWrite(texture.WrittenArea) == texture.WrittenArea)
            {
                page.DisposeFreeTextures(texture);
                continue;
            }

            // Same weight: keep the texture in place and write only newly exposed scroll strips (never overwritten).
            // Different weight: pick a free texture so recordings referencing the old headroom stay intact.
            if (texture is null || texture.Revision != weightBits)
            {
                texture = GetFreeTexture(page);
                page.DisposeFreeTextures(texture);
                if (texture is null && !TryCreateLargeTexture(cache, page, out texture))
                {
                    continue;
                }
            }

            var old = texture.Revision == weightBits ? texture.WrittenArea : default;
            var area = window.GetAreaToWrite(old);
            if (!TryWriteGainMapWindow(cache, page, gainMap, weight, texture, window, area, old))
            {
                cache.Fail(page);
                continue;
            }
            texture.Revision = weightBits;
            texture.WrittenArea = area;
            page.Texture = texture;
        }
    }

    private bool TryWriteGainMapWindow(ImageCache cache, ImagePage page, GainMapImage gainMap, double weight, ImageTexture target, ImageWindow window, Rect32 area, Rect32 old)
    {
        var sources = GetOrCreateSources(page, cache.TopFrame);
        if (!TryEnsureWindowBaseTexture(sources, gainMap.Base, target, window, area, out var baseTex))
        {
            return false;
        }

        try
        {
            var writer = _gainMapWriter ??= new(_device, GainMapPipelines);
            var template = GainMapWriter.CreateJobTemplate(gainMap, weight, baseTextureIsEncoded: !baseTex.IsFloat);
            var baseSize = gainMap.Base.Size;
            var mapSize = gainMap.GainMap.Size;
            var batch = writer.Begin(target);
            try
            {
                if (window.IsSmallCopy)
                {
                    var levelCount = target.Levels;
                    Span<Size32> mipSizes = stackalloc Size32[levelCount];
                    Span<GainMapMapping> mappings = stackalloc GainMapMapping[levelCount];
                    Span<Rect32> mapBounds = stackalloc Rect32[levelCount];
                    for (var i = 0; i < levelCount; i++)
                    {
                        mipSizes[i] = GetMipSize(target.Size, i);
                        mappings[i] = GainMapMapping.ForSmallCopy(baseSize, mapSize, window.Level, i, target.Size, mipSizes[i], gainMap.MapLevelOffset);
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
                else if (window.IsCrop)
                {
                    var mapping = GainMapMapping.ForWindow(baseSize, mapSize, window.Level, new(window.Area.Left, window.Area.Top), gainMap.MapLevelOffset);
                    var mapBounds = mapping.GetMapBounds(target.Size);
                    var sourceClip = GetStrictMapCrop(window.Area, baseSize, mapSize);
                    if (!TryEnsureLevelMap(sources, 0, gainMap.GainMap, mapping.MapLevel, mapBounds, sourceClip, out var rawMap))
                    {
                        return false;
                    }
                    var job = CreateLevelJob(template, mapping, Point32.Zero, Point32.Zero, target.Size, new(mapBounds.Left, mapBounds.Top));
                    batch.Dispatch(job, 0, baseTex, 0, rawMap, target.Size);
                }
                else if (old.IsEmpty)
                {
                    if (!DispatchWindowStrip(sources, gainMap, window, baseTex, template, target.Levels, area, ref batch))
                    {
                        return false;
                    }
                }
                else if (area != old)
                {
                    if (!DispatchWindowStrip(sources, gainMap, window, baseTex, template, target.Levels, new(area.Left, area.Top, area.Right, old.Top), ref batch)
                        || !DispatchWindowStrip(sources, gainMap, window, baseTex, template, target.Levels, new(area.Left, old.Top, old.Left, old.Bottom), ref batch)
                        || !DispatchWindowStrip(sources, gainMap, window, baseTex, template, target.Levels, new(old.Right, old.Top, area.Right, old.Bottom), ref batch)
                        || !DispatchWindowStrip(sources, gainMap, window, baseTex, template, target.Levels, new(area.Left, old.Bottom, area.Right, area.Bottom), ref batch))
                    {
                        return false;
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

    private bool DispatchWindowStrip(
        GainMapPageSources sources,
        GainMapImage gainMap,
        ImageWindow window,
        ImageTexture baseTex,
        in GpuGainMapJob template,
        int levels,
        Rect32 strip,
        ref GainMapWriter.Batch batch)
    {
        if (strip.IsEmpty)
        {
            return true;
        }

        var baseSize = gainMap.Base.Size;
        var mapSize = gainMap.GainMap.Size;
        for (var i = 0; i < levels; i++)
        {
            var imgLevel = window.Level + i;
            var windowBaseSize = ImageReducer.GetPixels(window.Area, imgLevel).Size;
            var windowMapping = GainMapMapping.ForWindow(baseSize, mapSize, imgLevel, new(window.Area.Left, window.Area.Top), gainMap.MapLevelOffset);
            var windowMapBounds = windowMapping.GetMapBounds(windowBaseSize);
            if (!TryEnsureLevelMap(sources, i, gainMap.GainMap, windowMapping.MapLevel, windowMapBounds, default, out var rawMap))
            {
                return false;
            }

            var stripBaseSize = ImageReducer.GetPixels(strip, imgLevel).Size;
            var stripMapping = GainMapMapping.ForWindow(baseSize, mapSize, imgLevel, new(strip.Left, strip.Top), gainMap.MapLevelOffset);
            var localOrigin = new Point32((strip.Left - window.Area.Left) >> imgLevel, (strip.Top - window.Area.Top) >> imgLevel);
            var job = CreateLevelJob(template, stripMapping, localOrigin, localOrigin, stripBaseSize, new(windowMapBounds.Left, windowMapBounds.Top));
            batch.Dispatch(job, i, baseTex, i, rawMap, stripBaseSize);
        }
        return true;
    }

    private void UpdateRollOff(ImageCache cache, int index)
    {
        var entry = cache[index];
        if (entry.Page is not { } page || !entry.Source.TryGetTarget(out var source) || source is not Bitmap bitmap)
        {
            return;
        }

        var headroom = entry.GainMapWeight;
        var headroomBits = BitConverter.DoubleToInt64Bits(headroom);
        if (page.Texture is { } current && current.Revision == headroomBits)
        {
            page.DisposeFreeTextures(current);
            return;
        }
        foreach (var existing in page.Textures)
        {
            if (existing.Revision == headroomBits)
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

        var sources = GetOrCreateSources(page, cache.TopFrame, mapSlots: 0);
        if (!TryEnsureWholeBaseTexture(sources, bitmap, page.Levels, out var baseTex))
        {
            cache.Fail(page);
            return;
        }

        try
        {
            var writer = _gainMapWriter ??= new(_device, GainMapPipelines);
            var rollOff = GainMapFormula.GetRollOffParameters(headroom, bitmap.PeakLuminance!.Value);
            var flags = bitmap.IsOpaque ? 1u : 0u;
            var batch = writer.BeginRollOff(next);
            try
            {
                for (var level = 0; level < page.Levels; level++)
                {
                    var levelSize = GetMipSize(bitmap.Size, level);
                    var job = new GpuRollOffJob
                    {
                        RollOff = rollOff,
                        TargetOrigin = 0,
                        AreaSize = GpuImage.Pack(levelSize.Width, levelSize.Height),
                        BaseLocalOrigin = 0,
                        Flags = flags,
                    };
                    batch.DispatchRollOff(job, level, baseTex, level, levelSize);
                }
                batch.Submit();
            }
            finally
            {
                batch.Dispose();
            }
        }
        catch (GraphicsException ex) when (ex is not GraphicsDeviceLostException)
        {
            cache.Fail(page);
            return;
        }

        next.Revision = headroomBits;
        page.Texture = next;
    }

    private void UpdateLargeRollOff(ImageCache cache, LargeImage image, Bitmap bitmap)
    {
        if (image.WholeIndex >= 0)
        {
            cache[image.WholeIndex].GainMapWeight = image.GainMapWeight;
            UpdateRollOff(cache, image.WholeIndex);
        }

        var headroom = image.GainMapWeight;
        var headroomBits = BitConverter.DoubleToInt64Bits(headroom);
        for (var i = image.Pages.Count - 1; i >= 0; i--)
        {
            var page = image.Pages[i];
            if (!cache.IsInFrame(page))
            {
                continue;
            }
            var window = page.Window!;
            var texture = page.Texture;
            if (texture is not null && texture.Revision == headroomBits && window.GetAreaToWrite(texture.WrittenArea) == texture.WrittenArea)
            {
                page.DisposeFreeTextures(texture);
                continue;
            }
            if (texture is null || texture.Revision != headroomBits)
            {
                texture = GetFreeTexture(page);
                page.DisposeFreeTextures(texture);
                if (texture is null && !TryCreateLargeTexture(cache, page, out texture))
                {
                    continue;
                }
            }

            var old = texture.Revision == headroomBits ? texture.WrittenArea : default;
            var area = window.GetAreaToWrite(old);
            if (!TryWriteRollOffWindow(cache, page, bitmap, headroom, texture, window, area, old))
            {
                cache.Fail(page);
                continue;
            }
            texture.Revision = headroomBits;
            texture.WrittenArea = area;
            page.Texture = texture;
        }
    }

    private bool TryWriteRollOffWindow(ImageCache cache, ImagePage page, Bitmap bitmap, double headroom, ImageTexture target, ImageWindow window, Rect32 area, Rect32 old)
    {
        var sources = GetOrCreateSources(page, cache.TopFrame, mapSlots: 0);
        if (!TryEnsureWindowBaseTexture(sources, bitmap, target, window, area, out var baseTex))
        {
            return false;
        }

        try
        {
            var writer = _gainMapWriter ??= new(_device, GainMapPipelines);
            var rollOff = GainMapFormula.GetRollOffParameters(headroom, bitmap.PeakLuminance!.Value);
            var flags = bitmap.IsOpaque ? 1u : 0u;
            var batch = writer.BeginRollOff(target);
            try
            {
                if (window.IsSmallCopy)
                {
                    for (var i = 0; i < target.Levels; i++)
                    {
                        var mipSize = GetMipSize(target.Size, i);
                        var job = new GpuRollOffJob { RollOff = rollOff, AreaSize = GpuImage.Pack(mipSize.Width, mipSize.Height), Flags = flags };
                        batch.DispatchRollOff(job, i, baseTex, i, mipSize);
                    }
                }
                else if (window.IsCrop)
                {
                    var job = new GpuRollOffJob { RollOff = rollOff, AreaSize = GpuImage.Pack(target.Size.Width, target.Size.Height), Flags = flags };
                    batch.DispatchRollOff(job, 0, baseTex, 0, target.Size);
                }
                else if (old.IsEmpty)
                {
                    DispatchRollOffStrip(window, baseTex, rollOff, flags, target.Levels, area, ref batch);
                }
                else if (area != old)
                {
                    DispatchRollOffStrip(window, baseTex, rollOff, flags, target.Levels, new(area.Left, area.Top, area.Right, old.Top), ref batch);
                    DispatchRollOffStrip(window, baseTex, rollOff, flags, target.Levels, new(area.Left, old.Top, old.Left, old.Bottom), ref batch);
                    DispatchRollOffStrip(window, baseTex, rollOff, flags, target.Levels, new(old.Right, old.Top, area.Right, old.Bottom), ref batch);
                    DispatchRollOffStrip(window, baseTex, rollOff, flags, target.Levels, new(area.Left, old.Bottom, area.Right, area.Bottom), ref batch);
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

    private static void DispatchRollOffStrip(ImageWindow window, ImageTexture baseTex, Vector4 rollOff, uint flags, int levels, Rect32 strip, ref GainMapWriter.Batch batch)
    {
        if (strip.IsEmpty)
        {
            return;
        }
        for (var i = 0; i < levels; i++)
        {
            var imgLevel = window.Level + i;
            var stripSize = ImageReducer.GetPixels(strip, imgLevel).Size;
            var localOrigin = GpuImage.Pack((strip.Left - window.Area.Left) >> imgLevel, (strip.Top - window.Area.Top) >> imgLevel);
            var job = new GpuRollOffJob
            {
                RollOff = rollOff,
                TargetOrigin = localOrigin,
                AreaSize = GpuImage.Pack(stripSize.Width, stripSize.Height),
                BaseLocalOrigin = localOrigin,
                Flags = flags,
            };
            batch.DispatchRollOff(job, i, baseTex, i, stripSize);
        }
    }

    private static GainMapPageSources GetOrCreateSources(ImagePage page, long frame, int mapSlots = -1)
    {
        var sources = page.GainMapSources ??= new(mapSlots < 0 ? page.Levels : mapSlots);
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
                    WriteArea(baseTex, window, baseBitmap.Pixels, baseBitmap.Format, baseBitmap.Alpha, new(baseTarget.Left, baseTarget.Top, baseTarget.Right, baseOld.Top));
                    WriteArea(baseTex, window, baseBitmap.Pixels, baseBitmap.Format, baseBitmap.Alpha, new(baseTarget.Left, baseOld.Top, baseOld.Left, baseOld.Bottom));
                    WriteArea(baseTex, window, baseBitmap.Pixels, baseBitmap.Format, baseBitmap.Alpha, new(baseOld.Right, baseOld.Top, baseTarget.Right, baseOld.Bottom));
                    WriteArea(baseTex, window, baseBitmap.Pixels, baseBitmap.Format, baseBitmap.Alpha, new(baseTarget.Left, baseOld.Bottom, baseTarget.Right, baseTarget.Bottom));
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
