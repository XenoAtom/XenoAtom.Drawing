// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>A pooled mipmapped <see cref="ImageTexture"/> holding the rasterized page of a plane for one frame.</summary>
internal sealed class PlaneTexturePage(ImageTexture texture) : TexturePage, IDisposable
{
    public ImageTexture ImageTexture { get; } = texture;

    public FrameUse LastUse;

    public override BindableResource Resource => ImageTexture.View;

    public void Dispose() => ImageTexture.Dispose();
}

/// <summary>Pools mipmapped <c>R16_G16_B16_A16_Float</c> textures for rasterized plane pages so steady-state frames allocate nothing.</summary>
internal sealed class PlaneTargets(GraphicsDevice device) : IDisposable
{
    private readonly GraphicsDevice _device = device;
    private readonly int _maxLength = (int)Math.Min(device.Adapter.Limits.MaxTextureSize, PlaneMath.DefaultMaxSide);
    private readonly List<PlaneTexturePage> _free = [];
    private readonly List<PlaneTexturePage> _taken = [];
    private FrameClock _clock;

    public int MaxTextureSize => _maxLength;

    internal int Count => _free.Count + _taken.Count;

    /// <summary>Gets how many textures were thrown out since this was created.</summary>
    public long RemovedCount { get; private set; }

    /// <summary>Gets the bytes of all textures with their levels.</summary>
    public long Bytes
    {
        get
        {
            var bytes = 0L;
            foreach (var page in _free)
            {
                bytes += GetBytes(page);
            }
            foreach (var page in _taken)
            {
                bytes += GetBytes(page);
            }
            return bytes;
        }
    }

    private static long GetBytes(PlaneTexturePage page) => ImageLevels.GetBytes(page.ImageTexture.Size, page.ImageTexture.Levels, isFloat: true);

    public void BeginFrame(FrameExtent extent = FrameExtent.Complete)
    {
        _clock.Begin(extent);
        ReleaseTaken();
        RemoveOlderThan(ListUse.FrameCount);
    }

    private void ReleaseTaken()
    {
        _free.AddRange(_taken);
        _taken.Clear();
    }

    /// <summary>Frees plane pages that do not fit, counting all levels, and returns the bytes left.</summary>
    public long TrimTo(long bytes)
    {
        ReleaseTaken();
        for (var i = _free.Count - 1; i >= 0; i--)
        {
            var cost = GetBytes(_free[i]);
            if (cost > bytes)
            {
                _free[i].Dispose();
                _free.RemoveAt(i);
                RemovedCount++;
            }
            else
            {
                bytes -= cost;
            }
        }
        return bytes;
    }

    /// <summary>Takes a pooled texture at least as large as <paramref name="size"/> with at least <paramref name="levels"/> mip levels.</summary>
    public PlaneTexturePage? TryTake(Size32 size, int levels)
    {
        try
        {
            return Take(size, levels);
        }
        catch (GraphicsException ex) when (ex is not GraphicsDeviceLostException)
        {
            RemoveOlderThan(1);
            return null;
        }
    }

    public void Clear()
    {
        RemovedCount += Count;
        foreach (var page in _free)
        {
            page.Dispose();
        }
        foreach (var page in _taken)
        {
            page.Dispose();
        }
        _free.Clear();
        _taken.Clear();
    }

    public void Dispose() => Clear();

    private PlaneTexturePage Take(Size32 size, int levels)
    {
        var (best, bestArea) = (-1, (long)size.Width * size.Height * LayerTargets.MaxTimesTooLarge + 1);
        for (var i = 0; i < _free.Count; i++)
        {
            var tex = _free[i].ImageTexture;
            if (tex.Readers.HasAny())
            {
                continue;
            }
            var area = (long)tex.Size.Width * tex.Size.Height;
            if (tex.Size.Width >= size.Width && tex.Size.Height >= size.Height && tex.Levels >= levels && area < bestArea)
            {
                (best, bestArea) = (i, area);
            }
        }

        PlaneTexturePage result;
        if (best >= 0)
        {
            result = _free[best];
            _free.RemoveAt(best);
        }
        else
        {
            var allocSize = new Size32(GetLength(size.Width), GetLength(size.Height));
            var allocLevels = Math.Max(levels, ImageLevels.GetCount(allocSize, isShared: false));
            result = new PlaneTexturePage(new ImageTexture(_device, allocSize, allocLevels, isFloat: true));
            RemoveOlderThan(LayerTargets.MaxAgeWhileGrowing, result.ImageTexture);
        }
        result.LastUse = _clock.Use(result.LastUse);
        _taken.Add(result);
        return result;
    }

    private int GetLength(int length)
    {
        var power = (int)BitOperations.RoundUpToPowerOf2((uint)Math.Max(length, 1));
        var step = Math.Min(power, Math.Max(power / 8, 16));
        return (int)Math.Min(((long)length + step - 1) / step * step, _maxLength);
    }

    private void RemoveOlderThan(int age, ImageTexture? replacement = null)
    {
        for (var i = _free.Count - 1; i >= 0; i--)
        {
            var page = _free[i];
            var old = page.ImageTexture;
            if (_clock.IsOld(page.LastUse, age) && !old.Readers.HasAny()
                && (replacement is null || (replacement.Levels >= old.Levels && LayerTargets.CanReplace(old.Texture, replacement.Texture))))
            {
                page.Dispose();
                _free.RemoveAt(i);
                RemovedCount++;
            }
        }
    }
}
