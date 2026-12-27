// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Collections;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing.Vulkan;

internal sealed partial class ImageCache
{
    // Synthetic keys for applied gain map / roll-off entries. Bits 61 and 62 are reserved for WholeImageKey and SmallCopyKey.
    private const long GainMapKeyStart = 1L << 58;

    private UnsafeDictionary<long, List<int>> _gainMaps = new();
    private long _gainMapKeyCount;

    /// <summary>Gets or creates an applied entry for a <see cref="GainMapImage"/> at a non-zero <paramref name="weight"/>.</summary>
    public int GetGainMap(GainMapImage source, double weight)
    {
        if (TryReuseApplied(source, weight, isVideo: false, out var list, out var reused))
        {
            return reused;
        }
        var smallLevel = 0;
        if (IsLargeGainMap(source.Size))
        {
            smallLevel = 1;
            while (!IsGainMapSmallCopy(ImageReducer.GetPixels(new(Point32.Zero, source.Size), smallLevel).Size))
            {
                smallLevel++;
            }
        }
        return CreateAppliedEntry(source, list, weight, AppliedImageKind.GainMap, ImageColors.Extended, smallLevel);
    }

    /// <summary>Gets or creates a per-level highlight roll-off entry for an HDR <see cref="Bitmap"/> at <paramref name="headroom"/>.</summary>
    public int GetRollOffBitmap(Bitmap source, double headroom)
    {
        if (TryReuseApplied(source, headroom, isVideo: false, out var list, out var reused))
        {
            return reused;
        }
        var smallLevel = ImageLevels.GetSmallLevel(source.Size, isFloat: true, isLive: false, _maxTextureSize, _maxBytes);
        return CreateAppliedEntry(source, list, headroom, AppliedImageKind.RollOff, source.Colors, smallLevel);
    }

    /// <summary>Gets or creates a rolled-off video entry for <paramref name="source"/> at effective <paramref name="headroom"/>.</summary>
    public int GetVideoRollOff(VideoImage source, double headroom)
    {
        if (TryReuseApplied(source, headroom, isVideo: true, out var list, out var reused))
        {
            return reused;
        }
        var key = GainMapKeyStart | ++_gainMapKeyCount;
        var levels = ImageLevels.GetCount(source.Size, isShared: false);
        var page = new ImagePage(_pageCount++, source.Size, levels, isFloat: true, isShared: false) { IsVideo = true };
        _pages.Add(page);
        return RegisterApplied(list, key, new()
        {
            Source = new(source),
            Id = key,
            GainMapSourceId = source.Id,
            Page = page,
            Size = source.Size,
            Levels = levels,
            HasLevels = true,
            Colors = ImageColors.Extended,
            Area = (long)source.Size.Width * source.Size.Height,
            GainMapWeight = headroom,
        }, isVideo: true);
    }

    /// <summary>Checks whether an applied gain-map, rolled-off bitmap, or rolled-off video entry at <paramref name="keyValue"/> was prepared in this frame (for OOM retry).</summary>
    public bool IsGainMapPrepared(ImageSource source, double keyValue, bool isWhole)
    {
        if (!_gainMaps.TryGetValue(source.Id, out var list))
        {
            return false;
        }
        for (var i = 0; i < list.Count; i++)
        {
            var index = list[i];
            ref readonly var entry = ref this[index];
            if (entry.LastFrame == _frame && entry.Page is not null && GetGainMapWeight(entry) == keyValue)
            {
                if (!isWhole || entry.Large is not { } large || IsLargerThanTexture(large.Size, isGainMap: large.IsGainMap))
                {
                    return true;
                }
                return _indices.TryGetValue(large.Key | WholeImageKey, out var whole) && this[whole].LastFrame == _frame && this[whole].Page is not null;
            }
        }
        return false;
    }

    // Finds an entry matching keyValue, or reuses an entry idle in this frame so moving headroom allocates nothing.
    private bool TryReuseApplied(ImageSource source, double keyValue, bool isVideo, out List<int> list, out int index)
    {
        if (!_gainMaps.TryGetValue(source.Id, out list!))
        {
            list = [];
            _gainMaps.Add(source.Id, list);
        }

        for (var i = 0; i < list.Count; i++)
        {
            index = list[i];
            ref var entry = ref this[index];
            if (entry.Page is not null && GetGainMapWeight(entry) == keyValue)
            {
                MarkAppliedUsed(index, isVideo);
                return true;
            }
        }

        for (var i = 0; i < list.Count; i++)
        {
            index = list[i];
            ref var entry = ref this[index];
            if (entry.Page is not null && entry.LastFrame < _firstFrame)
            {
                SetGainMapWeight(ref entry, keyValue);
                MarkAppliedUsed(index, isVideo);
                return true;
            }
        }

        index = -1;
        return false;
    }

    private int CreateAppliedEntry(ImageSource source, List<int> list, double keyValue, AppliedImageKind kind, ImageColors colors, int smallLevel)
    {
        var key = GainMapKeyStart | ++_gainMapKeyCount;
        CachedImage entry;
        if (smallLevel > 0)
        {
            var large = new LargeImage(source, colors, isFloat: true, smallLevel, key, kind) { GainMapWeight = keyValue };
            entry = new()
            {
                Source = new(source),
                Id = key,
                GainMapSourceId = source.Id,
                Page = _pageOfLargeImages,
                Size = source.Size,
                Colors = colors,
                Large = large,
            };
        }
        else
        {
            var page = CreateAppliedPage(source.Size, kind);
            entry = new()
            {
                Source = new(source),
                Id = key,
                GainMapSourceId = source.Id,
                Page = page,
                Size = source.Size,
                Levels = page.Levels,
                HasLevels = true,
                Colors = colors,
                Area = (long)source.Size.Width * source.Size.Height,
                GainMapWeight = keyValue,
            };
        }
        return RegisterApplied(list, key, entry, isVideo: false);
    }

    private int RegisterApplied(List<int> list, long key, CachedImage entry, bool isVideo)
    {
        var created = AddImage(entry);
        _indices.Add(key, created);
        list.Add(created);
        MarkAppliedUsed(created, isVideo);
        return created;
    }

    private void MarkAppliedUsed(int index, bool isVideo)
    {
        if (isVideo)
        {
            Use(index, isLive: true);
            this[index].Page!.BeginLevels(_firstFrame);
        }
        else
        {
            Use(index, isLive: this[index].Large is null);
        }
    }

    // Creates a dedicated applied page with all mip levels from the start so it never enters AddLevels.
    private ImagePage CreateAppliedPage(Size32 size, AppliedImageKind kind)
    {
        var levels = ImageLevels.GetCount(size, ImageLevels.IsShared(size, isLive: false));
        var page = new ImagePage(_pageCount++, size, levels, isFloat: true, isShared: false) { AppliedKind = kind };
        _pages.Add(page);
        return page;
    }

    private bool IsLargeGainMap(Size32 size)
        => IsLargerThanTexture(size, isGainMap: true)
           || (Math.Max(size.Width, size.Height) > ImageLevels.MaxSharedSize
               && ImageLevels.GetBytes(size, ImageLevels.GetCount(size, isShared: false), isFloat: true) > _maxBytes / 16);

    private bool IsGainMapSmallCopy(Size32 size)
        => !IsLargerThanTexture(size, isGainMap: true)
           && (ImageLevels.GetBytes(size, ImageLevels.GetCount(size, isShared: false), isFloat: true) <= _maxBytes / 64
               || Math.Max(size.Width, size.Height) == 1);

    private static double GetGainMapWeight(in CachedImage entry) => entry.Large is { } large ? large.GainMapWeight : entry.GainMapWeight;

    private void SetGainMapWeight(ref CachedImage entry, double weight)
    {
        if (entry.Large is { } large)
        {
            large.GainMapWeight = weight;
            foreach (var page in large.Pages)
            {
                TouchGainMapSources(page);
            }
            if (_indices.TryGetValue(large.Key | WholeImageKey, out var whole))
            {
                TouchGainMapSources(this[whole].Page);
            }
        }
        else
        {
            entry.GainMapWeight = weight;
            TouchGainMapSources(entry.Page);
        }
    }

    private void TouchGainMapSources(ImagePage? page)
    {
        if (page?.GainMapSources is { } sources)
        {
            sources.LastWeightChangeFrame = _topFrame;
        }
    }

    private void RemoveGainMapEntry(int index, long sourceId)
    {
        if (_gainMaps.TryGetValue(sourceId, out var list))
        {
            list.Remove(index);
            if (list.Count == 0)
            {
                _gainMaps.Remove(sourceId);
            }
        }
    }

    private void ClearGainMaps() => _gainMaps.Clear();
}
