// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing.Vulkan;

internal enum GainMapSourceKind : byte
{
    None = 0,
    WholeRawMap = 1,
    BaseWindow = 2,
    RawMapWindow = 3,
    BaseSmallCopy = 4,
    RawMapSmallCopy = 5,
    BaseCrop = 6,
    RawMapCrop = 7,
}

internal readonly record struct GainMapSourceKey(GainMapSourceKind Kind, long Id, int Level, Rect32 Area);

internal sealed partial class ImageCache
{
    // Synthetic keys for applied gain map entries. Bits 61 and 62 are reserved for WholeImageKey and SmallCopyKey.
    private const long GainMapKeyStart = 1L << 58;

    private Dictionary<long, List<int>>? _gainMaps;
    private Dictionary<GainMapSourceKey, ImagePage>? _gainMapSources;
    private long _gainMapKeyCount;

    /// <summary>Gets or creates an applied entry for a <see cref="GainMapImage"/> at a non-zero <paramref name="weight"/>.</summary>
    public int GetGainMap(GainMapImage source, double weight)
    {
        _gainMaps ??= [];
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
            var levels = ImageLevels.GetCount(source.Size, ImageLevels.IsShared(source.Size, isLive: false));
            var page = new ImagePage(_pageCount++, source.Size, levels: 1, isFloat: true, isShared: false) { IsGainMap = true };
            _pages.Add(page);
            created = AddImage(new()
            {
                Source = new(source),
                Id = key,
                GainMapSourceId = source.Id,
                Page = page,
                Size = source.Size,
                Levels = levels,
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

    /// <summary>Checks whether a gain map entry at <paramref name="weight"/> was prepared in this frame (for OOM retry).</summary>
    public bool IsGainMapPrepared(GainMapImage source, double weight, bool isWhole)
    {
        if (_gainMaps is null || !_gainMaps.TryGetValue(source.Id, out var list))
        {
            return false;
        }
        for (var i = 0; i < list.Count; i++)
        {
            var index = list[i];
            ref readonly var entry = ref this[index];
            if (entry.LastFrame == _frame && entry.Page is not null && GetGainMapWeight(entry) == weight)
            {
                if (!isWhole || entry.Large is not { } large || IsLargerThanTexture(large.Size))
                {
                    return true;
                }
                return _indices.TryGetValue(large.Key | WholeImageKey, out var whole) && this[whole].LastFrame == _frame && this[whole].Page is not null;
            }
        }
        return false;
    }

    /// <summary>
    /// Gets or creates the ordinary <see cref="ImageCache"/> entry for <paramref name="baseBitmap"/> so a gain map shares
    /// the exact same page as a direct draw of <see cref="GainMapImage.Base"/>.
    /// </summary>
    public int GetOrCreateBaseForGainMap(Bitmap baseBitmap, int neededLevels, out bool needsUpload, out bool needsLevels)
    {
        needsUpload = false;
        needsLevels = false;
        var index = GetImage(baseBitmap, baseBitmap.Format.NeedsFloat, isLive: false);
        ref var entry = ref this[index];
        if (entry.Large is { } large)
        {
            Use(large);
            index = GetWholeImage(large);
            entry = ref this[index];
        }
        if (entry.Page is { } page)
        {
            // Remove from _newImages because ImageStore uploads it immediately for GainMap.comp.
            for (var i = _newImages.Count - 1; i >= 0; i--)
            {
                if (_newImages[i] == index)
                {
                    _newImages.RemoveAt(i);
                    needsUpload = true;
                    break;
                }
            }
            if (page.Texture is null)
            {
                needsUpload = true;
            }
            if (neededLevels > 1 && !entry.HasLevels)
            {
                if (!page.IsShared && page.Levels < entry.Levels)
                {
                    page.SetLevels(entry.Levels);
                }
                needsLevels = true;
            }
        }
        return index;
    }

    /// <summary>Gets or creates an ordinary cache page for a gain map source (raw map or window slice).</summary>
    public ImagePage GetOrCreateGainMapSourcePage(in GainMapSourceKey key, Size32 size, int levels, bool isFloat, bool isRawMap, bool isGrayRawMap = false)
    {
        _gainMapSources ??= [];
        if (!_gainMapSources.TryGetValue(key, out var page))
        {
            page = new ImagePage(_pageCount++, size, levels, isFloat, isShared: false)
            {
                SourceKey = key,
                LiveArea = 1,
            };
            if (isRawMap)
            {
                page.SetRawBytes(levels, isGrayRawMap);
            }
            _pages.Add(page);
            _gainMapSources.Add(key, page);
        }
        page.LastFrame = _frame;
        return page;
    }

    private bool IsLargeGainMap(Size32 size)
        => IsLargerThanTexture(size)
           || (Math.Max(size.Width, size.Height) > ImageLevels.MaxSharedSize
               && ImagePage.GetBytes(size, ImageLevels.GetCount(size, isShared: false), isFloat: true) > _maxBytes / 16);

    private bool IsGainMapSmallCopy(Size32 size)
        => !IsLargerThanTexture(size)
           && (ImagePage.GetBytes(size, ImageLevels.GetCount(size, isShared: false), isFloat: true) <= _maxBytes / 64
               || Math.Max(size.Width, size.Height) == 1);

    private void UseGainMap(int index)
    {
        var isLarge = this[index].Large is not null;
        Use(index, isLive: !isLarge);
    }

    private static double GetGainMapWeight(in CachedImage entry) => entry.Large is { } large ? large.GainMapWeight : entry.GainMapWeight;

    private static void SetGainMapWeight(ref CachedImage entry, double weight)
    {
        if (entry.Large is { } large)
        {
            large.GainMapWeight = weight;
        }
        else
        {
            entry.GainMapWeight = weight;
        }
    }

    private void RemoveGainMapEntry(int index, long sourceId)
    {
        if (_gainMaps is not null && _gainMaps.TryGetValue(sourceId, out var list))
        {
            list.Remove(index);
            if (list.Count == 0)
            {
                _gainMaps.Remove(sourceId);
            }
        }
    }

    private void RemoveGainMapSourcePage(ImagePage page) => _gainMapSources?.Remove(page.SourceKey);

    private void ClearGainMaps()
    {
        _gainMaps?.Clear();
        _gainMapSources?.Clear();
    }
}
