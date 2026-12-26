// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing.Vulkan;

// The shapes that need the shader for all paints. Its code for rare paints makes every pixel slower, also one of another shape.
internal sealed partial class FrameBuilder
{
    private UnsafeList<DrawRange> _rareDraws = new();
    private (int First, int End) _cutDraws;
    private UnsafeList<InstanceRun> _instanceRuns = new();
    private UnsafeList<int> _divided = new();
    private UnsafeList<GpuInstance> _innerParts = new();

    /// <summary>
    /// Gets the draws with a paint that <see cref="GpuPaint.IsRare"/>, or with a clip that has tiles, in their order. In a small clip, the parts of a shape
    /// that the clip does not cut are among them.
    /// </summary>
    public ReadOnlySpan<DrawRange> RareDraws => _rareDraws.AsSpan();

    /// <summary>Gets whether a draw that is not rare can have an image or a layer as its paint.</summary>
    public bool HasCommonImages { get; private set; }

    /// <summary>Gets whether a draw that is not rare can have a gradient.</summary>
    public bool HasCommonGradients { get; private set; }

    /// <summary>
    /// Finds the <see cref="RareDraws"/>, and puts the instances in their order if a pass needs more than one draw call. The images must be complete.
    /// </summary>
    /// <param name="minClipPixels">From how many pixels on a clip is so large that what it does not cut is common.</param>
    public void CompleteDraws(long minClipPixels)
    {
        BeginCutDraws(Draws.Count);
        _divided.Clear();
        (HasCommonImages, HasCommonGradients) = (true, Paints.HasGradients);
        if (Paints.HasRarePaints || HasLargeTileClip(minClipPixels))
        {
            FindRareDraws(minClipPixels);
        }
        if (_waiting.Count > 0 && (Images.Batches.Length > 1 || _rareDraws.Count > 0))
        {
            // The ones of tiles that were not ready came last.
            Solids.AsSpan().Sort(static (left, right) => left.Draw.CompareTo(right.Draw));
        }
        foreach (var draw in _divided.AsSpan())
        {
            PutInnerPartsLast(draw);
        }
    }

    /// <summary>Gets whether a pass has one of the <see cref="RareDraws"/>.</summary>
    /// <param name="pass">The pass, after <see cref="LayerPlan.Complete"/>.</param>
    public bool HasRareDraws(in LayerPass pass)
    {
        if (_rareDraws.Count > 0)
        {
            foreach (var range in Layers.GetRanges(pass))
            {
                var i = InstanceRuns.FindRange(_rareDraws.AsSpan(), range.First);
                if (i < _rareDraws.Count && _rareDraws[i].First < range.End)
                {
                    return true;
                }
            }
        }
        return false;
    }

    /// <summary>Divides instances of a pass into rare and common ones, until the next call: <see cref="InstanceRuns.Find"/>.</summary>
    public ReadOnlySpan<InstanceRun> GetRuns(ReadOnlySpan<GpuInstance> instances, int first, int end, long minCommonPixels)
    {
        InstanceRuns.Find(_rareDraws.AsSpan(), instances, first, end, minCommonPixels, ref _instanceRuns);
        return _instanceRuns.AsSpan();
    }

    // In a clip with tiles, a shape has two draws: for what the clip cuts, and for what is inside of it. Their parts come row by row, so they take turns. They
    // share no pixel, so the inner ones can come after all others of their shape.
    private void PutInnerPartsLast(int draw)
    {
        // The shapes before and after it are in their order, so this finds its first part.
        var parts = Instances.AsSpan()[ImageBatches.Find(draw, Instances.AsSpan())..];
        var count = 0;
        _innerParts.Clear();
        foreach (var part in parts)
        {
            if (part.DrawIndex > draw + 1)
            {
                break;
            }
            if (part.DrawIndex == draw)
            {
                parts[count++] = part; // This place was read before
            }
            else
            {
                _innerParts.Add(part);
            }
        }
        _innerParts.AsSpan().CopyTo(parts[count..]);
    }

    // Ends the last draws with tiles in their clips, and starts others. A frame can have thousands of small ones, so nobody looks for them later.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void BeginCutDraws(int draw)
    {
        if (_cutDraws.First < _cutDraws.End)
        {
            _rareDraws.Add(new(_cutDraws.First, _cutDraws.End));
        }
        _cutDraws = (draw, draw);
    }

    private bool HasLargeTileClip(long minPixels)
    {
        if (HasTileClips)
        {
            foreach (ref readonly var clip in _clips.AsSpan())
            {
                if (clip.TileClip != 0 && IsLarge(clip, minPixels))
                {
                    return true;
                }
            }
        }
        return false;
    }

    // The clip as a whole, so the size of the area that is drawn changes nothing.
    private static bool IsLarge(in ClipState clip, long minPixels) => (long)clip.Pixels.Width * clip.Pixels.Height >= minPixels;

    // Looks at all draws of the complete frame. Those of a paint need not follow each other: a glyph with colors can be between two others of its text.
    private void FindRareDraws(long minClipPixels)
    {
        _rareDraws.Clear();
        (HasCommonImages, HasCommonGradients) = (false, false);
        var draws = Draws.AsSpan();
        var paints = Paints.Paints;
        var first = -1;
        for (var i = 0; i < draws.Length; i++)
        {
            ref readonly var draw = ref draws[i];
            if (HasTiles((int)draw.Clip))
            {
                first = first < 0 ? i : first;
                if (IsLarge(_clips.UnsafeGetRefAt((int)draw.Clip), minClipPixels))
                {
                    _divided.Add(i);
                }
                else
                {
                    i++; // Its other draw, for what is inside
                }
                continue;
            }
            var flags = draw.Color.W < 0 ? paints[(int)draw.Color.X].Flags : 0;
            if (draw.Color.W < 0 && GpuPaint.IsRare(flags))
            {
                first = first < 0 ? i : first;
                continue;
            }
            if (first >= 0)
            {
                _rareDraws.Add(new(first, i));
                first = -1;
            }
            if (draw.Color.W < 0)
            {
                var kind = (GpuPaintKind)(flags & 0xFF);
                HasCommonImages |= kind is GpuPaintKind.Image or GpuPaintKind.Layer;
                HasCommonGradients |= kind is GpuPaintKind.LinearStops or GpuPaintKind.CircleStops or GpuPaintKind.SweepStops;
            }
        }
        if (first >= 0)
        {
            _rareDraws.Add(new(first, draws.Length));
        }
    }
}
