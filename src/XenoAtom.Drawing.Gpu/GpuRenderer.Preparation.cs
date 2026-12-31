// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Gpu;

// Creates pipelines before a frame needs them.
internal sealed partial class GpuRenderer
{
    // The target of the last frame, and what of its options counts here. The next one will be alike. Only a DrawingSurface has the last item.
    private (OutputDescription Output, RenderOptions Options, SurfaceOptions? Surface)? _lastTarget;

    /// <summary>See the member with this name of the public renderer.</summary>
    public Task PrepareAsync(Picture picture, CancellationToken cancellationToken = default)
        => _lastTarget is { } last ? PrepareAsync(picture, last.Output, last.Options, last.Surface, cancellationToken) : PrepareAsync(picture, null, default, surface: null, cancellationToken);

    /// <summary>See the member with this name of the public renderer.</summary>
    public Task PrepareAsync(Picture picture, OutputDescription target, in RenderOptions options, CancellationToken cancellationToken = default)
        => PrepareAsync(picture, target, options, surface: null, cancellationToken);

    private Task PrepareAsync(Picture picture, OutputDescription? target, in RenderOptions options, SurfaceOptions? surface, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(picture);
        ObjectDisposedException.ThrowIf(_isDisposed, typeof(PublicRenderer));
        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromCanceled(cancellationToken);
        }
        var hasModes = (picture.Content.Effects & PictureEffects.Blends) != 0;
        TargetPlan? knownPlan = target is { } wanted ? GetPlan(wanted, options, hasModes, surface, nameof(target)) : null;
        var finder = new PipelineFinder(_slots);
        try
        {
            finder.Find(picture, new(options.BlendSpace.Normalize(), knownPlan is not { IsClipped: false })); // Most targets have numbers from 0 to 1
        }
        finally
        {
            _slots.Clear();
        }

        // The last item of a set can draw all shapes. A frame then lets another thread create the ones that are faster for what it has.
        const int allShapes = (int)FrameContent.Effects;
        var (missing, output, keepsAlpha) = (new List<Action>(), LayerTargets.Output, false);
        if (knownPlan is { } plan && target is { } known)
        {
            (output, keepsAlpha) = (plan.WorkingFormat is { } format ? WorkingTarget.GetOutput(format) : known, plan.KeepsAlpha);
            Add(GetPipelines(output, HasSubpixels(options, plan), plan.BlendSpace, plan.IsClipped).Shapes, allShapes);
            if (plan.UsesOutputPass)
            {
                Add(GetOutputPass().GetPipelines(known, plan, options), 0);
            }
            else if (!options.ContinuesTarget || !hasModes)
            {
                AddConversion(plan.WorkingFormat is null ? null : known, options.Background is not null);
            }
            else if (plan.WorkingFormat != known.ColorAttachments[0].Format)
            {
                AddConversion(output, hasBackground: true); // The old pixels come from the target, and go back
                AddConversion(known, hasBackground: true);
            }
        }
        foreach (var mixing in finder.Pages)
        {
            Add(GetPipelines(LayerTargets.Output, hasSubpixels: false, mixing.BlendSpace, mixing.IsClipped).Shapes, allShapes);
            Add(GetPipelines(LayerTargets.OutputWithoutDepth, hasSubpixels: false, mixing.BlendSpace, mixing.IsClipped).Shapes, allShapes);
        }
        foreach (var mixing in finder.SeamlessLayers)
        {
            Add(GetSeamlessPipelines(mixing.BlendSpace, mixing.IsClipped), allShapes);
        }
        var targetIsDisplayP3 = knownPlan?.BlendSpace.IsDisplayP3() ?? options.BlendSpace.Normalize().IsDisplayP3();
        foreach (var (mode, isDisplayP3) in finder.Modes)
        {
            AddMode(mode, LayerTargets.Output, keepsAlpha: false, isDisplayP3);
            AddMode(mode, LayerTargets.OutputWithoutDepth, keepsAlpha: false, isDisplayP3);
            if (hasModes && isDisplayP3 == targetIsDisplayP3)
            {
                AddMode(mode, output, keepsAlpha, isDisplayP3);
            }
        }
        if (finder.HasPlanes)
        {
            Add(GetBlendPipelines(BlendWay.Plane, BlendMode.SourceOver, LayerTargets.Output, keepsAlpha: false, isDisplayP3: false), 0);
            Add(GetBlendPipelines(BlendWay.Plane, BlendMode.SourceOver, LayerTargets.OutputWithoutDepth, keepsAlpha: false, isDisplayP3: false), 0);
            if (!targetIsDisplayP3)
            {
                Add(GetBlendPipelines(BlendWay.Plane, BlendMode.SourceOver, output, keepsAlpha: false, isDisplayP3: false), 0);
            }
        }
        if (finder.HasDisplayP3Planes)
        {
            Add(GetBlendPipelines(BlendWay.Plane, BlendMode.SourceOver, LayerTargets.Output, keepsAlpha: false, isDisplayP3: true), 0);
            Add(GetBlendPipelines(BlendWay.Plane, BlendMode.SourceOver, LayerTargets.OutputWithoutDepth, keepsAlpha: false, isDisplayP3: true), 0);
            if (targetIsDisplayP3)
            {
                Add(GetBlendPipelines(BlendWay.Plane, BlendMode.SourceOver, output, keepsAlpha: false, isDisplayP3: true), 0);
            }
        }
        if (finder.HasSpaces)
        {
            Add(_seamlessPlanePipelines, 0);
        }
        if (finder.HasDisplayP3Spaces)
        {
            Add(_seamlessPlanePipelines, 1);
        }
        foreach (var way in finder.FilterWays)
        {
            Add(_filterPipelines, way - BlendWay.Filter);
        }
        AddConversion(finder.HasConvertedPage ? new(null, new OutputAttachmentDescription(LayerTargets.Format)) : null, hasBackground: true);
        if (finder.HasVideos)
        {
            Add(_imageStore.VideoPipelines, 0);
        }
        if (finder.HasHdrVideos)
        {
            Add(_imageStore.VideoPipelines, 1);
        }
        if (finder.HasGainMaps)
        {
            Add(_imageStore.GainMapPipelines, 0);
        }
        if (finder.HasRollOffBitmaps)
        {
            Add(_imageStore.GainMapPipelines, 1);
        }
        return missing.Count == 0 ? Task.CompletedTask : Task.Run(() =>
        {
            foreach (var create in missing)
            {
                cancellationToken.ThrowIfCancellationRequested();
                create();
            }
        }, cancellationToken);

        void AddConversion(OutputDescription? target, bool hasBackground)
        {
            if (target is { } output)
            {
                Add(GetConvertPipelines(output, hasBackground), 0);
            }
        }

        void AddMode(BlendMode mode, OutputDescription output, bool keepsAlpha, bool isDisplayP3)
        {
            Add(GetBlendPipelines(BlendUse.GetWay(mode, HasSecondColor), mode, output, keepsAlpha, isDisplayP3), 0);
            if (mode == BlendMode.Plus)
            {
                Add(GetLimitPipelines(output), 0);
            }
        }

        void Add<T>(PipelineSet<T> pipelines, int index) where T : class, IDisposable
        {
            if (!pipelines.Has(index))
            {
                missing.Add(() => pipelines.GetExact(index));
            }
        }
    }

    // Three coverages for a pixel need something opaque below, and a target of the renderer is transparent at first.
    private bool HasSubpixels(in RenderOptions options, in TargetPlan plan) => options.TextOrder != SubpixelOrder.None && plan.WorkingFormat is null && _subpixelShaders.Length > 0;

    // How a frame gets into its target.
    private static TargetPlan GetPlan(OutputDescription target, in RenderOptions options, bool hasModes, SurfaceOptions? surface, string parameterName)
    {
        options.CheckTarget();
        if (target.ColorAttachments.Length != 1 || target.SampleCount != TextureSampleCount.Count1)
        {
            throw new ArgumentException("The framebuffer needs one color target with one sample for each pixel.", parameterName);
        }
        var format = target.ColorAttachments[0].Format;
        if (!TargetPlan.TryCreate(format, options, out var plan, isSurface: surface.HasValue))
        {
            throw new ArgumentException($"The format {format} of the color target is not supported.", parameterName);
        }
        return !hasModes ? plan : options.ContinuesTarget ? plan.WithOldPixels(format, surface?.IsOpaque == true) : plan.WithWorkingTarget();
    }
}
