// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Collections;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing.Vulkan;

internal sealed partial class ImageCache
{
    // Synthetic keys for applied gain map entries. Bits 61 and 62 are reserved for WholeImageKey and SmallCopyKey.
    private const long GainMapKeyStart = 1L << 58;

    private UnsafeDictionary<long, List<int>> _gainMaps = new();
    private long _gainMapKeyCount;

    /// <summary>Gets or creates an applied entry for a <see cref="GainMapImage"/> at a non-zero <paramref name="weight"/>.</summary>
    public int GetGainMap(GainMapImage source, double weight)
    {
        if (!_gainMaps.TryGetValue(source.Id, out var list))
        {
            list = [];
            _gainMaps.Add(source.Id, list);
        }

        // Pass 1: exact weight match.
        for (var i = 0; i < list.Count; i++)
        {
            var index = list[i];
            ref var entry = ref this[index];
            if (entry.Page is not null && GetGainMapWeight(entry) == weight)
            {
                UseGainMap(index);
                return index;
            }
        }

        // Pass 2: reuse an entry not used in this frame so moving headroom allocates nothing.
        for (var i = 0; i < list.Count; i++)
        {
            var index = list[i];
            ref var entry = ref this[index];
            if (entry.Page is not null && entry.LastFrame < _firstFrame)
            {
                SetGainMapWeight(ref entry, weight);
                UseGainMap(index);
                return index;
            }
        }

        // Pass 3: create a new entry (first use, or a second weight for the same photo in the same frame).
        var key = GainMapKeyStart | ++_gainMapKeyCount;
        int created;
        if (IsLargeGainMap(source.Size))
        {
            var smallLevel = 1;
            while (!IsGainMapSmallCopy(ImageReducer.GetPixels(new(Point32.Zero, source.Size), smallLevel).Size))
            {
                smallLevel++;
            }
            var large = new LargeImage(source, ImageColors.Extended, isFloat: true, smallLevel, key) { GainMapWeight = weight };
            created = AddImage(new()
            {
                Source = new(source),
                Id = key,
                GainMapSourceId = source.Id,
                Page = _pageOfLargeImages,
                Size = source.Size,
                Colors = ImageColors.Extended,
                Large = large,
            });
        }
        else
        {
            var page = CreateAppliedPage(source.Size, isGainMap: true, isRollOff: false);
            created = AddImage(new()
            {
                Source = new(source),
                Id = key,
                GainMapSourceId = source.Id,
                Page = page,
                Size = source.Size,
                Levels = page.Levels,
                HasLevels = true,
                Colors = ImageColors.Extended,
                Area = (long)source.Size.Width * source.Size.Height,
                GainMapWeight = weight,
            });
        }

        _indices.Add(key, created);
        list.Add(created);
        UseGainMap(created);
        return created;
    }

    /// <summary>Gets or creates a per-level highlight roll-off entry for an HDR <see cref="Bitmap"/> at <paramref name="headroom"/>.</summary>
    public int GetRollOffBitmap(Bitmap source, double headroom)
    {
        if (!_gainMaps.TryGetValue(source.Id, out var list))
        {
            list = [];
            _gainMaps.Add(source.Id, list);
        }

        for (var i = 0; i < list.Count; i++)
        {
            var index = list[i];
            ref var entry = ref this[index];
            if (entry.Page is not null && GetGainMapWeight(entry) == headroom)
            {
                UseGainMap(index);
                return index;
            }
        }

        for (var i = 0; i < list.Count; i++)
        {
            var index = list[i];
            ref var entry = ref this[index];
            if (entry.Page is not null && entry.LastFrame < _firstFrame)
            {
                SetGainMapWeight(ref entry, headroom);
                UseGainMap(index);
                return index;
            }
        }

        var key = GainMapKeyStart | ++_gainMapKeyCount;
        int created;
        if (ImageLevels.GetSmallLevel(source.Size, isFloat: true, isLive: false, _maxTextureSize, _maxBytes) is > 0 and var smallLevel)
        {
            var large = new LargeImage(source, source.Colors, isFloat: true, smallLevel, key, isRollOff: true) { GainMapWeight = headroom };
            created = AddImage(new()
            {
                Source = new(source),
                Id = key,
                GainMapSourceId = source.Id,
                Page = _pageOfLargeImages,
                Size = source.Size,
                Colors = source.Colors,
                Large = large,
            });
        }
        else
        {
            var page = CreateAppliedPage(source.Size, isGainMap: false, isRollOff: true);
            created = AddImage(new()
            {
                Source = new(source),
                Id = key,
                GainMapSourceId = source.Id,
                Page = page,
                Size = source.Size,
                Levels = page.Levels,
                HasLevels = true,
                Colors = source.Colors,
                Area = (long)source.Size.Width * source.Size.Height,
                GainMapWeight = headroom,
            });
        }

        _indices.Add(key, created);
        list.Add(created);
        UseGainMap(created);
        return created;
    }

    /// <summary>Gets or creates a rolled-off video entry for <paramref name="source"/> at effective <paramref name="headroom"/>.</summary>
    public int GetVideoRollOff(VideoImage source, double headroom)
    {
        if (!_gainMaps.TryGetValue(source.Id, out var list))
        {
            list = [];
            _gainMaps.Add(source.Id, list);
        }

        for (var i = 0; i < list.Count; i++)
        {
            var index = list[i];
            ref var entry = ref this[index];
            if (entry.Page is not null && entry.GainMapWeight == headroom)
            {
                Use(index, isLive: true);
                entry.Page.BeginLevels(_firstFrame);
                return index;
            }
        }

        for (var i = 0; i < list.Count; i++)
        {
            var index = list[i];
            ref var entry = ref this[index];
            if (entry.Page is not null && entry.LastFrame < _firstFrame)
            {
                entry.GainMapWeight = headroom;
                Use(index, isLive: true);
                entry.Page.BeginLevels(_firstFrame);
                return index;
            }
        }

        var key = GainMapKeyStart | ++_gainMapKeyCount;
        var levels = ImageLevels.GetCount(source.Size, isShared: false);
        var page = new ImagePage(_pageCount++, source.Size, levels, isFloat: true, isShared: false) { IsVideo = true };
        _pages.Add(page);
        var created = AddImage(new()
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
        });
        _indices.Add(key, created);
        list.Add(created);
        Use(created, isLive: true);
        page.BeginLevels(_firstFrame);
        return created;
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

    // Creates a dedicated applied page with all mip levels from the start so it never enters AddLevels.
    private ImagePage CreateAppliedPage(Size32 size, bool isGainMap, bool isRollOff)
    {
        var levels = ImageLevels.GetCount(size, ImageLevels.IsShared(size, isLive: false));
        var page = new ImagePage(_pageCount++, size, levels, isFloat: true, isShared: false) { IsGainMap = isGainMap, IsRollOff = isRollOff };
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

    private void UseGainMap(int index)
    {
        var isLarge = this[index].Large is not null;
        Use(index, isLive: !isLarge);
    }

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
