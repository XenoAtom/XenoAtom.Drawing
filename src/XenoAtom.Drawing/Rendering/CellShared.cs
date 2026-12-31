// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Collections;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>What a <see cref="CellRenderer"/> shares with the ones that draw the blurred layers in it, in each other.</summary>
/// <param name="limits">The limits of the first one.</param>
/// <param name="costPerHelper">How much work there must be for each thread that helps.</param>
/// <param name="layerBytes">The budget for spare targets, in bytes.</param>
internal sealed class CellShared(CellLimits limits, int costPerHelper = SharedWork.DefaultCostPerHelper, long? layerBytes = null)
{
    // After so many frames whose glyphs had no place, each frame begins without the ones of the frames before it.
    private const int MaxGlyphRestarts = 64;

    // This is enough for a target with 65,536 pixels on each side.
    private const int MaxLargeDivisions = 1024;

    private readonly BlurRows _blurRows = new(costPerHelper);
    private readonly BlurBatchWork _blurBatch = new(limits, costPerHelper);
    private LiveImages? _images;
    private FrameCancellation? _scope;
    private bool _readsWritableBitmapsDirectly;

    /// <summary>Gets or sets whether <see cref="LiveImages"/> reads <see cref="WritableBitmap"/> pixels directly under their read locks.</summary>
    public bool ReadsWritableBitmapsDirectly
    {
        get => _readsWritableBitmapsDirectly;
        set
        {
            _readsWritableBitmapsDirectly = value;
            if (_images is not null)
            {
                _images.ReadsDirectly = value;
            }
        }
    }

    /// <summary>Gets or sets what counts the parts of the frame, or null if nobody asks.</summary>
    public CellCounters? Counters { get; set; }

    public Action? OnCancellationCheck { get; set; }
    public FrameCancellation? Cancellation => Rows.Cancellation;

    public FrameCancellation? BeginCancellation(CancellationToken token)
    {
        if (!token.CanBeCanceled)
        {
            return null;
        }
        OnCancellationCheck?.Invoke();
        token.ThrowIfCancellationRequested();
        var scope = _scope ??= new(this);
        scope.Begin(token);
        return scope;
    }

    public void SetCancellation(FrameCancellation? cancellation)
    {
        Rows.Cancellation = _blurRows.Cancellation = _blurBatch.Cancellation = Reducer.Cancellation = GainMaps.Cancellation = Images.Cancellation = Spaces.Cancellation = Limiter.Cancellation = cancellation;
    }

    public void EndFrame()
    {
        Images.EndFrame();
        _pictures.Clear();
        Surfaces.EndFrame(Cancellation?.IsCancellationRequested == true);
    }

    // The pictures of the passes of a filter that somebody still reads.
    private UnsafeList<LightSurface?> _pictures = new();

    /// <summary>Gets how much work there must be for each thread that helps.</summary>
    public int CostPerHelper { get; } = costPerHelper;

    /// <summary>Gets or sets how many threads can help the one that draws. At first, there is none.</summary>
    public int MaxHelpers
    {
        get => Rows.MaxHelpers;
        set => Rows.MaxHelpers = _blurRows.MaxHelpers = _blurBatch.MaxHelpers = Reducer.MaxHelpers = GainMaps.MaxHelpers = value;
    }

    /// <summary>The limits from which the batch workers get their inner limits.</summary>
    public CellLimits Limits => limits;

    /// <summary>Gets what draws the cells.</summary>
    public CellRows Rows { get; } = new(costPerHelper);

    /// <summary>Gets the workers that make the smaller levels of large bitmaps.</summary>
    public ImageReducer Reducer { get; } = new(costPerHelper);

    /// <summary>Gets the workers that apply gain maps across rows.</summary>
    public GainMapRows GainMaps { get; } = new(costPerHelper);

    /// <summary>Gets what cuts the pictures that cost more than their limit. It comes before all others.</summary>
    public WorkLimiter Limiter { get; } = new();

    /// <summary>Gets the images whose pixels can change.</summary>
    public LiveImages Images => _images ??= new(Limiter) { MaxBytesOfPictures = ImageBudget.HasValue ? long.MaxValue : ImageLevels.DefaultMaxBytes, ReadsDirectly = _readsWritableBitmapsDirectly };

    /// <summary>Gets the combined budget for all image copies, or null for the usual limit on picture pixels alone.</summary>
    public long? ImageBudget { get; init; }

    /// <summary>Gets the pictures of the glyphs that have colors of their own.</summary>
    public GlyphPaintings Paintings { get; } = new();

    /// <summary>Gets the colors of the gradients.</summary>
    public GradientPiecesCache Pieces { get; } = new();

    /// <summary>Gets the pictures of the blurs.</summary>
    public LightSurfaces Surfaces { get; } = new(limits.SurfacePixels, layerBytes / LightSurface.BytesPerPixel);

    /// <summary>Gets the cached <see cref="PlaneSpace"/> plans for the current frame so multi-band divisions never rebuild a space.</summary>
    public SpacePlans Spaces { get; } = new();

    /// <summary>How often a part can still be divided.</summary>
    public int DivisionsLeft;

    /// <summary>How often a large part can still be divided because of its blurs, which does not count for <see cref="DivisionsLeft"/>.</summary>
    public int LargeDivisionsLeft;

    /// <summary>Gets whether something in the picture had no place and was divided.</summary>
    public bool IsDivided => DivisionsLeft < limits.Divisions || LargeDivisionsLeft < MaxLargeDivisions;

    /// <summary>
    /// How often a frame can still be built again because its glyphs have no place. All blurred layers in it are drawn again then, and the ones in them,
    /// so a few layers in each other could take forever.
    /// </summary>
    public int GlyphRestartsLeft;

    // What the lists of the largest frame needed.
    private long _listSize;

    /// <summary>Says how large the lists of a frame are: of a part of the picture, or of a blurred layer.</summary>
    /// <param name="size">The bytes in them, about.</param>
    public void AddListSize(long size) => _listSize = Math.Max(_listSize, size);

    /// <summary>Gets about how many bytes the lists have needed since the last call: the ones of a frame, and the ones of the threads that draw it.</summary>
    public long TakeListSize()
    {
        var size = _listSize + Rows.TakeListSize() + _blurRows.TakeListSize() + _blurBatch.TakeListSize();
        _listSize = 0;
        return size;
    }

    /// <summary>Begins a picture, and copies the images whose pixels can change. All parts of the picture draw these copies.</summary>
    /// <param name="content">What to draw.</param>
    /// <param name="view">The full target rectangle for plane page planning.</param>
    /// <param name="area">Which pixels of the target are drawn, and the ones around them that its backdrops read.</param>
    /// <param name="options">How to draw it.</param>
    /// <param name="extent">How much of the target is drawn.</param>
    /// <param name="slots">What the slots show, as far as somebody has read them for this frame, or null.</param>
    /// <param name="headroom">The display headroom of the target, or null when unset.</param>
    /// <param name="target">The target bitmap when drawing into a <see cref="WritableBitmap"/>, or null for a <see cref="BitmapSpan"/>.</param>
    /// <exception cref="NotSupportedException">The picture has an image that only a GPU can read, without a fallback.</exception>
    /// <exception cref="InvalidOperationException">This thread already reads or writes an image.</exception>
    public void Begin(in PictureContent content, Rect32 view, in PixelArea area, in RenderOptions options, FrameExtent extent = FrameExtent.Complete, FrameSlots? slots = null, double? headroom = null, WritableBitmap? target = null)
    {
        BeginPicture();
        Surfaces.Begin(extent);
        Spaces.Clear();
        Paintings.BeginFrame();
        Pieces.BeginFrame(extent);
        Images.Update(content, view, area, options, extent, slots, headroom, target);
    }

    /// <summary>Gives the frame, or a picture image that is drawn before it, all of its limits.</summary>
    public void BeginPicture() => (DivisionsLeft, LargeDivisionsLeft, GlyphRestartsLeft) = (limits.Divisions, MaxLargeDivisions, MaxGlyphRestarts);

    /// <summary>Draws the passes of a filter.</summary>
    /// <param name="plan">The passes.</param>
    /// <param name="content">The content, which goes back to <see cref="Surfaces"/>, or null if the passes read none.</param>
    /// <param name="pictures">What each <see cref="FilterStepKind.Picture"/> has drawn, which goes back too, or null if nobody can see something of it.</param>
    /// <returns>The result, or null if there was no place for one of the pictures.</returns>
    public LightSurface? TryDraw(FilterPlan plan, LightSurface? content, ReadOnlySpan<LightSurface?> pictures)
    {
        var passes = plan.Passes;
        _pictures.Clear();
        _pictures.Add(content);
        var picture = 0;
        for (var i = 1; i < passes.Length; i++)
        {
            _pictures.Add(passes[i].Step.Kind == FilterStepKind.Picture ? pictures[picture++] : null);
        }
        for (var i = 1; i < passes.Length; i++)
        {
            ref readonly var pass = ref passes[i];
            if (pass.Step.Pixels.IsEmpty || pass.Step.Kind == FilterStepKind.Picture)
            {
                continue;
            }
            var target = Surfaces.TryRent(pass.Step.Pixels);
            _pictures[i] = target;
            if (target is null)
            {
                ReturnPictures();
                return null;
            }
            var (first, second) = (GetPicture(pass.First), GetPicture(pass.Second)); // None if its steps make all colors
            if (pass.Step.Kind == FilterStepKind.Points)
            {
                _blurRows.Draw(plan, i, first, second, target);
            }
            else
            {
                _blurRows.Draw(pass.Step, passes[pass.First.Pass].Step, first!, target);
            }
            ReturnIfDone(pass.First, i);
            ReturnIfDone(pass.Second, i);
        }
        var result = _pictures[plan.Result];
        _pictures[plan.Result] = null;
        ReturnPictures();
        return result;

        LightSurface? GetPicture(FilterRead read) => read.Pass < 0 ? null : _pictures[read.Pass];

        void ReturnIfDone(FilterRead read, int reader)
        {
            if (GetPicture(read) is { } picture && plan.Passes[read.Pass].LastReader == reader)
            {
                _pictures[read.Pass] = null;
                Surfaces.Return(picture);
            }
        }

        void ReturnPictures()
        {
            foreach (ref var picture in _pictures.AsSpan())
            {
                if (picture is not null)
                {
                    Surfaces.Return(picture);
                    picture = null;
                }
            }
        }
    }

    /// <summary>Draws all pending independent small blurred layers in parallel.</summary>
    public bool TryDrawPendingBlurs(CellFrame frame, in PictureContent rootContent)
        => _blurBatch.TryDraw(frame, rootContent, this);

    /// <summary>Draws the steps of a blur.</summary>
    /// <param name="steps">The steps, from the last one to the content.</param>
    /// <param name="content">The content, which goes back to <see cref="Surfaces"/>.</param>
    /// <returns>The last picture, or null if there was no place for one of them.</returns>
    public LightSurface? TryBlur(ReadOnlySpan<FilterStep> steps, LightSurface content)
    {
        for (var i = steps.Length - 2; i >= 0; i--)
        {
            ref readonly var step = ref steps[i];
            if (step.Kind == FilterStepKind.Copy)
            {
                continue; // Nobody writes the pixels while they are read
            }
            var target = Surfaces.TryRent(step.Pixels);
            if (target is not null)
            {
                _blurRows.Draw(step, steps[i + 1], content, target);
            }
            Surfaces.Return(content);
            if (target is null)
            {
                return null;
            }
            content = target;
        }
        return content;
    }
}
