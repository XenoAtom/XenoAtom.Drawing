// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
using XenoAtom.Drawing.Helpers;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan;

internal sealed partial class ImageStore
{
    private void UpdateGainMap(ImageCache cache, int index)
    {
        ref var image = ref cache[index];
        if (image.Page is not { } page || !image.Source.TryGetTarget(out var source) || source is not GainMapImage gainMap)
        {
            return;
        }

        var weight = image.GainMapWeight;
        var weightBits = BitConverter.DoubleToInt64Bits(weight);
        var neededLevels = page.Levels;

        // If the current texture already has this weight and all needed levels, do nothing and leave source pages untouched so they age out first.
        if (page.Texture is { } current && current.Revision == weightBits && current.Levels >= neededLevels)
        {
            page.DisposeFreeTextures(current);
            image.HasLevels = current.Levels > 1;
            return;
        }

        // Reuse an existing texture in the page if it already holds this exact weight (e.g. alternating between two headrooms).
        foreach (var existing in page.Textures)
        {
            if (existing.Revision == weightBits && existing.Levels == neededLevels)
            {
                page.Texture = existing;
                page.DisposeFreeTextures(existing);
                image.HasLevels = existing.Levels > 1;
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

        if (!TryEnsureWholeBase(cache, gainMap.Base, neededLevels, out var baseTex, out var basePlace)
            || !TryEnsureWholeRawMap(cache, gainMap, neededLevels, out var rawMap))
        {
            cache.Fail(page);
            return;
        }

        try
        {
            var writer = _gainMapWriter ??= new(_device);
            var template = GainMapWriter.CreateJobTemplate(gainMap, weight, baseTextureIsEncoded: !baseTex.IsFloat);
            var baseSize = gainMap.Base.Size;
            var mapSize = gainMap.GainMap.Size;
            using var batch = writer.Begin(next);
            for (var level = 0; level < neededLevels; level++)
            {
                var baseLevelSize = GetMipSize(baseSize, level);
                var mapLevel = GainMapFormula.GetMapLevel(baseLevelSize, mapSize);
                var mapLevelSize = GetMipSize(mapSize, mapLevel);
                var job = template;
                job.TargetOrigin = 0;
                job.AreaSize = GpuImage.Pack(baseLevelSize.Width, baseLevelSize.Height);
                job.BaseGlobalOrigin = 0;
                job.BaseFullSize = job.AreaSize;
                job.BaseLocalOrigin = GpuImage.Pack(basePlace.X >> level, basePlace.Y >> level);
                job.MapGlobalOrigin = 0;
                job.MapFullSize = GpuImage.Pack(mapLevelSize.Width, mapLevelSize.Height);
                batch.Dispatch(job, level, baseTex, level, rawMap, mapLevel, baseLevelSize);
            }
            batch.Submit();
        }
        catch (GraphicsException ex) when (ex is not GraphicsDeviceLostException)
        {
            cache.Fail(page);
            return;
        }

        next.Revision = weightBits;
        page.Texture = next;
        image.HasLevels = next.Levels > 1;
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

            // Fast path: current texture already covers NeededArea at this weight. Do not touch source pages so they age out first.
            if (page.Texture is { } current && current.Revision == weightBits && window.GetAreaToWrite(current.WrittenArea) == current.WrittenArea)
            {
                page.DisposeFreeTextures(current);
                continue;
            }

            // Check if another texture on the page already holds this weight and area.
            ImageTexture? ready = null;
            foreach (var candidate in page.Textures)
            {
                if (candidate.Revision == weightBits && candidate.Levels == page.Levels && window.GetAreaToWrite(candidate.WrittenArea) == candidate.WrittenArea)
                {
                    ready = candidate;
                    break;
                }
            }
            if (ready is not null)
            {
                page.Texture = ready;
                page.DisposeFreeTextures(ready);
                continue;
            }

            // If weight changed, pick a free texture whose readers are finished (never overwrite a texture still read by an older recording).
            var texture = page.Texture;
            if (texture is null || texture.Revision != weightBits || texture.Readers.HasAny())
            {
                texture = GetFreeTexture(page);
                page.DisposeFreeTextures(texture);
            }
            if (texture is null && !TryCreateLargeTexture(cache, page, out texture))
            {
                continue;
            }

            var old = texture.Revision == weightBits ? texture.WrittenArea : default;
            var area = window.GetAreaToWrite(old);
            if (!TryWriteGainMapWindow(cache, gainMap, weight, texture, window, area, old))
            {
                cache.Fail(page);
                continue;
            }
            texture.Revision = weightBits;
            texture.WrittenArea = area;
            page.Texture = texture;
        }
    }

    private bool TryWriteGainMapWindow(ImageCache cache, GainMapImage gainMap, double weight, ImageTexture target, ImageWindow window, Rect32 area, Rect32 old)
    {
        if (window.IsSmallCopy)
        {
            return TryWriteGainMapSmallCopy(cache, gainMap, weight, target, window);
        }
        if (window.IsCrop)
        {
            return TryWriteGainMapCrop(cache, gainMap, weight, target, window);
        }

        // Regular window: ensure base source window covers area (reused across frames while headroom moves).
        var baseKey = new GainMapSourceKey(GainMapSourceKind.BaseWindow, gainMap.Base.Id, window.Level, window.Area);
        var basePage = cache.GetOrCreateGainMapSourcePage(baseKey, target.Size, target.Levels, gainMap.Base.Format.NeedsFloat, isRawMap: false);
        if (basePage.Texture is null && !TryCreateTexture(basePage))
        {
            cache.Fail(basePage);
            return false;
        }
        var baseTex = basePage.Texture!;
        var baseOld = baseTex.WrittenArea;
        if (!baseOld.Contains(area))
        {
            var baseTargetArea = baseOld.IsEmpty ? area : Rect32.Union(baseOld, area);
            if (baseOld.IsEmpty)
            {
                WriteArea(baseTex, window, gainMap.Base.Pixels, gainMap.Base.Format, gainMap.Base.Alpha, baseTargetArea);
            }
            else if (baseTargetArea != baseOld)
            {
                WriteArea(baseTex, window, gainMap.Base.Pixels, gainMap.Base.Format, gainMap.Base.Alpha, new(baseTargetArea.Left, baseTargetArea.Top, baseTargetArea.Right, baseOld.Top));
                WriteArea(baseTex, window, gainMap.Base.Pixels, gainMap.Base.Format, gainMap.Base.Alpha, new(baseTargetArea.Left, baseOld.Top, baseOld.Left, baseOld.Bottom));
                WriteArea(baseTex, window, gainMap.Base.Pixels, gainMap.Base.Format, gainMap.Base.Alpha, new(baseOld.Right, baseOld.Top, baseTargetArea.Right, baseOld.Bottom));
                WriteArea(baseTex, window, gainMap.Base.Pixels, gainMap.Base.Format, gainMap.Base.Alpha, new(baseTargetArea.Left, baseOld.Bottom, baseTargetArea.Right, baseTargetArea.Bottom));
            }
            baseTex.WrittenArea = baseTargetArea;
        }

        try
        {
            var writer = _gainMapWriter ??= new(_device);
            var template = GainMapWriter.CreateJobTemplate(gainMap, weight, baseTextureIsEncoded: !baseTex.IsFloat);
            var batch = writer.Begin(target);
            try
            {
                if (old.IsEmpty)
                {
                    if (!DispatchWindowStrip(cache, gainMap, window, baseTex, template, target.Levels, area, ref batch))
                    {
                        return false;
                    }
                }
                else if (area != old)
                {
                    if (!DispatchWindowStrip(cache, gainMap, window, baseTex, template, target.Levels, new(area.Left, area.Top, area.Right, old.Top), ref batch)
                        || !DispatchWindowStrip(cache, gainMap, window, baseTex, template, target.Levels, new(area.Left, old.Top, old.Left, old.Bottom), ref batch)
                        || !DispatchWindowStrip(cache, gainMap, window, baseTex, template, target.Levels, new(old.Right, old.Top, area.Right, old.Bottom), ref batch)
                        || !DispatchWindowStrip(cache, gainMap, window, baseTex, template, target.Levels, new(area.Left, old.Bottom, area.Right, area.Bottom), ref batch))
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
        ImageCache cache,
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

        var baseFull0 = new Rect32(Point32.Zero, gainMap.Base.Size);
        var mapFull0 = new Rect32(Point32.Zero, gainMap.GainMap.Size);
        for (var i = 0; i < levels; i++)
        {
            var imgLevel = window.Level + i;
            var baseFullSize = ImageReducer.GetPixels(baseFull0, imgLevel).Size;
            var mapLevel = GainMapFormula.GetMapLevel(baseFullSize, gainMap.GainMap.Size, hasPartialPixels: true);
            var mapFullSize = ImageReducer.GetPixels(mapFull0, mapLevel).Size;

            // Compute global base pixels for this strip and for the whole window (so raw map source is allocated once for the window).
            var stripBasePixels = ImageReducer.GetPixels(strip, imgLevel);
            var windowBasePixels = ImageReducer.GetPixels(window.Area, imgLevel);
            var windowMapBounds = GainMapFormula.GetMapWindowBounds(windowBasePixels, baseFullSize, mapFullSize);

            if (!TryEnsureWindowRawMap(cache, gainMap, mapLevel, windowMapBounds, out var rawMap))
            {
                return false;
            }

            var localOrigin = new Point32((strip.Left - window.Area.Left) >> imgLevel, (strip.Top - window.Area.Top) >> imgLevel);
            var job = template;
            job.TargetOrigin = GpuImage.Pack(localOrigin.X, localOrigin.Y);
            job.AreaSize = GpuImage.Pack(stripBasePixels.Width, stripBasePixels.Height);
            job.BaseGlobalOrigin = GpuImage.Pack(stripBasePixels.Left, stripBasePixels.Top);
            job.BaseFullSize = GpuImage.Pack(baseFullSize.Width, baseFullSize.Height);
            job.BaseLocalOrigin = job.TargetOrigin;
            job.MapGlobalOrigin = GpuImage.Pack(windowMapBounds.Left, windowMapBounds.Top);
            job.MapFullSize = GpuImage.Pack(mapFullSize.Width, mapFullSize.Height);
            batch.Dispatch(job, i, baseTex, i, rawMap, 0, stripBasePixels.Size);
        }
        return true;
    }

    private bool TryWriteGainMapSmallCopy(ImageCache cache, GainMapImage gainMap, double weight, ImageTexture target, ImageWindow window)
    {
        var baseKey = new GainMapSourceKey(GainMapSourceKind.BaseSmallCopy, gainMap.Base.Id, window.Level, window.Area);
        var basePage = cache.GetOrCreateGainMapSourcePage(baseKey, target.Size, target.Levels, gainMap.Base.Format.NeedsFloat, isRawMap: false);
        if (basePage.Texture is null)
        {
            if (!TryCreateTexture(basePage))
            {
                cache.Fail(basePage);
                return false;
            }
            WriteArea(basePage.Texture!, window, gainMap.Base.Pixels, gainMap.Base.Format, gainMap.Base.Alpha, window.Area);
            basePage.Texture!.WrittenArea = window.Area;
        }
        var baseTex = basePage.Texture!;

        // Raw non-sRGB small copy of the gain map.
        var mapSmallLevel = GainMapFormula.GetMapLevel(target.Size, gainMap.GainMap.Size, hasPartialPixels: true);
        var mapSmallPixels = ImageReducer.GetPixels(new(Point32.Zero, gainMap.GainMap.Size), mapSmallLevel);
        var mapLevels = ImageLevels.GetCount(mapSmallPixels.Size, isShared: false);
        var isGray = gainMap.GainMap.Format == BitmapFormat.Gray8Srgb;
        var mapKey = new GainMapSourceKey(GainMapSourceKind.RawMapSmallCopy, gainMap.Id, mapSmallLevel, mapSmallPixels);
        var mapPage = cache.GetOrCreateGainMapSourcePage(mapKey, mapSmallPixels.Size, mapLevels, isFloat: false, isRawMap: true, isGrayRawMap: isGray);
        if (mapPage.RawMap is null)
        {
            try
            {
                var raw = new RawMapTexture(_device, mapSmallPixels.Size, mapLevels, isGray);
                var bpp = gainMap.GainMap.Format.BytesPerPixel;
                var level0 = GC.AllocateUninitializedArray<byte>(checked(mapSmallPixels.Width * mapSmallPixels.Height * bpp));
                GainMapKernels.ReduceRawRegion(gainMap.GainMap.Pixels, gainMap.GainMap.Size, gainMap.GainMap.Format, mapSmallLevel, mapSmallPixels, level0);
                _device.UpdateTexture<byte>(raw.Texture, level0, 0, 0, 0, (uint)mapSmallPixels.Width, (uint)mapSmallPixels.Height, 1, 0, 0);
                var prev = new ImagePixels(level0, mapSmallPixels.Size, gainMap.GainMap.Format, BitmapAlpha.Opaque);
                for (var lvl = 1; lvl < mapLevels; lvl++)
                {
                    prev = GainMapKernels.HalveRaw(prev.Bytes, prev.Size, prev.Format);
                    _device.UpdateTexture<byte>(raw.Texture, prev.Bytes, 0, 0, 0, (uint)prev.Size.Width, (uint)prev.Size.Height, 1, (uint)lvl, 0);
                }
                raw.WrittenLevels = mapLevels;
                mapPage.RawMap = raw;
            }
            catch (GraphicsException ex) when (ex is not GraphicsDeviceLostException)
            {
                cache.Fail(mapPage);
                return false;
            }
        }
        var rawMap = mapPage.RawMap!;

        try
        {
            var writer = _gainMapWriter ??= new(_device);
            var template = GainMapWriter.CreateJobTemplate(gainMap, weight, baseTextureIsEncoded: !baseTex.IsFloat);
            using var batch = writer.Begin(target);
            for (var i = 0; i < target.Levels; i++)
            {
                var baseLevelSize = GetMipSize(target.Size, i);
                var mapTexLevel = GainMapFormula.GetMapLevel(baseLevelSize, rawMap.Size);
                var mapLevelSize = GetMipSize(rawMap.Size, mapTexLevel);
                var job = template;
                job.TargetOrigin = 0;
                job.AreaSize = GpuImage.Pack(baseLevelSize.Width, baseLevelSize.Height);
                job.BaseGlobalOrigin = 0;
                job.BaseFullSize = job.AreaSize;
                job.BaseLocalOrigin = 0;
                job.MapGlobalOrigin = 0;
                job.MapFullSize = GpuImage.Pack(mapLevelSize.Width, mapLevelSize.Height);
                batch.Dispatch(job, i, baseTex, i, rawMap, mapTexLevel, baseLevelSize);
            }
            batch.Submit();
            return true;
        }
        catch (GraphicsException ex) when (ex is not GraphicsDeviceLostException)
        {
            return false;
        }
    }

    private bool TryWriteGainMapCrop(ImageCache cache, GainMapImage gainMap, double weight, ImageTexture target, ImageWindow window)
    {
        var baseKey = new GainMapSourceKey(GainMapSourceKind.BaseCrop, gainMap.Base.Id, window.Level, window.Area);
        var basePage = cache.GetOrCreateGainMapSourcePage(baseKey, target.Size, 1, gainMap.Base.Format.NeedsFloat, isRawMap: false);
        if (basePage.Texture is null)
        {
            if (!TryCreateTexture(basePage))
            {
                cache.Fail(basePage);
                return false;
            }
            WriteArea(basePage.Texture!, window, gainMap.Base.Pixels, gainMap.Base.Format, gainMap.Base.Alpha, window.Area);
            basePage.Texture!.WrittenArea = window.Area;
        }
        var baseTex = basePage.Texture!;

        var baseFullSize = ImageReducer.GetPixels(new(Point32.Zero, gainMap.Base.Size), window.Level).Size;
        var mapLevel = GainMapFormula.GetMapLevel(baseFullSize, gainMap.GainMap.Size, hasPartialPixels: true);
        var mapFullSize = ImageReducer.GetPixels(new(Point32.Zero, gainMap.GainMap.Size), mapLevel).Size;
        var cropBaseGlobal = new Rect32(window.Area.Left >> window.Level, window.Area.Top >> window.Level,
            Math.Min((window.Area.Left >> window.Level) + target.Size.Width, baseFullSize.Width),
            Math.Min((window.Area.Top >> window.Level) + target.Size.Height, baseFullSize.Height));
        var mapBounds = GainMapFormula.GetMapWindowBounds(cropBaseGlobal, baseFullSize, mapFullSize);
        if (!TryEnsureWindowRawMap(cache, gainMap, mapLevel, mapBounds, out var rawMap))
        {
            return false;
        }

        try
        {
            var writer = _gainMapWriter ??= new(_device);
            var job = GainMapWriter.CreateJobTemplate(gainMap, weight, baseTextureIsEncoded: !baseTex.IsFloat);
            job.TargetOrigin = 0;
            job.AreaSize = GpuImage.Pack(target.Size.Width, target.Size.Height);
            job.BaseGlobalOrigin = GpuImage.Pack(cropBaseGlobal.Left, cropBaseGlobal.Top);
            job.BaseFullSize = GpuImage.Pack(baseFullSize.Width, baseFullSize.Height);
            job.BaseLocalOrigin = 0;
            job.MapGlobalOrigin = GpuImage.Pack(mapBounds.Left, mapBounds.Top);
            job.MapFullSize = GpuImage.Pack(mapFullSize.Width, mapFullSize.Height);
            using var batch = writer.Begin(target);
            batch.Dispatch(job, 0, baseTex, 0, rawMap, 0, target.Size);
            batch.Submit();
            return true;
        }
        catch (GraphicsException ex) when (ex is not GraphicsDeviceLostException)
        {
            return false;
        }
    }

    private bool TryEnsureWholeBase(ImageCache cache, Bitmap baseBitmap, int neededLevels, [NotNullWhen(true)] out ImageTexture? texture, out Point32 place)
    {
        texture = null;
        place = default;
        var baseIndex = cache.GetOrCreateBaseForGainMap(baseBitmap, neededLevels, out var needsUpload, out var needsLevels);
        ref var baseImage = ref cache[baseIndex];
        if (baseImage.Page is not { } basePage)
        {
            return false;
        }

        if (needsUpload)
        {
            if (basePage.Texture is null && !TryCreateTexture(basePage))
            {
                cache.Fail(basePage);
                return false;
            }
            if (basePage.IsShared)
            {
                var area = new Rect32(Point32.Zero, baseImage.Size);
                using var batch = _writer.Begin(basePage.Texture!, (int)ImageWriter.GetLength(baseBitmap.Format, baseImage.Size));
                batch.AddPixels(baseBitmap.Pixels, baseBitmap.Stride, baseBitmap.Format, baseBitmap.Alpha, area, baseImage.Place);
                if (needsLevels)
                {
                    batch.AddLevels(baseImage.Size, area, baseImage.Place, baseImage.Levels);
                    baseImage.HasLevels = true;
                    needsLevels = false;
                }
                batch.Submit();
            }
            else
            {
                Write(basePage.Texture!, ref baseImage);
                needsLevels = false;
            }
        }

        if (needsLevels && !baseImage.HasLevels)
        {
            var old = basePage.Texture!;
            var dst = old;
            if (old.Levels < basePage.Levels)
            {
                if (!TryCreateTexture(basePage, out var larger))
                {
                    cache.FailLevels(basePage);
                    return false;
                }
                dst = larger;
            }
            using (var batch = _writer.Begin(dst, 0))
            {
                if (dst != old)
                {
                    batch.CopyPixels(old, new(Point32.Zero, old.Size), Point32.Zero, 1);
                }
                batch.AddLevels(baseImage.Size, new(Point32.Zero, baseImage.Size), baseImage.Place, baseImage.Levels);
                baseImage.HasLevels = true;
                batch.Submit();
            }
            if (dst != old)
            {
                dst.Revision = old.Revision;
                basePage.Texture = dst;
                basePage.Textures.Remove(old);
                old.Dispose();
            }
        }

        texture = basePage.Texture!;
        place = baseImage.Place;
        return texture.Levels >= neededLevels;
    }

    private bool TryEnsureWholeRawMap(ImageCache cache, GainMapImage gainMap, int baseLevels, [NotNullWhen(true)] out RawMapTexture? rawMap)
    {
        rawMap = null;
        var mapBitmap = gainMap.GainMap;
        var maxMapLevel = 0;
        for (var level = 0; level < baseLevels; level++)
        {
            var baseLevelSize = GetMipSize(gainMap.Base.Size, level);
            maxMapLevel = Math.Max(maxMapLevel, GainMapFormula.GetMapLevel(baseLevelSize, mapBitmap.Size));
        }

        var neededMapLevels = maxMapLevel + 1;
        var isGray = mapBitmap.Format == BitmapFormat.Gray8Srgb;
        var totalLevels = ImageLevels.GetCount(mapBitmap.Size, isShared: false);
        var key = new GainMapSourceKey(GainMapSourceKind.WholeRawMap, gainMap.Id, 0, default);
        var page = cache.GetOrCreateGainMapSourcePage(key, mapBitmap.Size, totalLevels, isFloat: false, isRawMap: true, isGrayRawMap: isGray);
        if (page.RawMap is null)
        {
            try
            {
                page.RawMap = new RawMapTexture(_device, mapBitmap.Size, totalLevels, isGray);
            }
            catch (GraphicsException ex) when (ex is not GraphicsDeviceLostException)
            {
                cache.Fail(page);
                return false;
            }
        }

        rawMap = page.RawMap;
        if (rawMap.WrittenLevels < neededMapLevels)
        {
            var pyramid = gainMap.RawGainMapLevels;
            pyramid.Prepare(maxMapLevel);
            for (var lvl = rawMap.WrittenLevels; lvl < neededMapLevels; lvl++)
            {
                ref readonly var levelPixels = ref pyramid.GetLevel(lvl);
                _device.UpdateTexture<byte>(rawMap.Texture, levelPixels.Bytes, 0, 0, 0, (uint)levelPixels.Size.Width, (uint)levelPixels.Size.Height, 1, (uint)lvl, 0);
            }
            rawMap.WrittenLevels = neededMapLevels;
        }
        return true;
    }

    private bool TryEnsureWindowRawMap(ImageCache cache, GainMapImage gainMap, int mapLevel, Rect32 mapBounds, [NotNullWhen(true)] out RawMapTexture? rawMap)
    {
        rawMap = null;
        var mapBitmap = gainMap.GainMap;
        var isGray = mapBitmap.Format == BitmapFormat.Gray8Srgb;
        var key = new GainMapSourceKey(GainMapSourceKind.RawMapWindow, gainMap.Id, mapLevel, mapBounds);
        var page = cache.GetOrCreateGainMapSourcePage(key, mapBounds.Size, levels: 1, isFloat: false, isRawMap: true, isGrayRawMap: isGray);
        if (page.RawMap is null)
        {
            try
            {
                page.RawMap = new RawMapTexture(_device, mapBounds.Size, levels: 1, isGray);
            }
            catch (GraphicsException ex) when (ex is not GraphicsDeviceLostException)
            {
                cache.Fail(page);
                return false;
            }
        }
        rawMap = page.RawMap;
        if (rawMap.WrittenArea != mapBounds)
        {
            var bpp = mapBitmap.Format.BytesPerPixel;
            using var buffer = new PooledBuffer<byte>(checked(mapBounds.Width * mapBounds.Height * bpp));
            GainMapKernels.ReduceRawRegion(mapBitmap.Pixels, mapBitmap.Size, mapBitmap.Format, mapLevel, mapBounds, buffer.Span);
            _device.UpdateTexture<byte>(rawMap.Texture, buffer.Span, 0, 0, 0, (uint)mapBounds.Width, (uint)mapBounds.Height, 1, 0, 0);
            rawMap.WrittenArea = mapBounds;
        }
        return true;
    }

    private static Size32 GetMipSize(Size32 size, int level)
        => new(Math.Max(1, size.Width >> level), Math.Max(1, size.Height >> level));
}
