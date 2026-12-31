// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan;

// Creates pipelines before a frame needs them.
public sealed partial class VulkanRenderer
{
    // The target of the last frame, and what of its options counts here. The next one will be alike. Only a DrawingSurface has the last item.
    private (OutputDescription Output, RenderOptions Options, SurfaceOptions? Surface)? _lastTarget;

    /// <summary>Creates the pipelines that a picture needs, on another thread, so that the first frame with it does not wait for them.</summary>
    /// <param name="picture">The picture. All in it counts: layers with their filters and blend modes, planes, pictures, videos, and what its image slots show now.</param>
    /// <param name="cancellationToken">Stops preparing remaining pipelines. A pipeline already being created finishes first.</param>
    /// <returns>A task that ends when all is there. It has the exception if something cannot be created.</returns>
    /// <remarks>
    /// <para>
    /// The next frame should have a target with the same format and the same options as the last one, because the pipelines are the ones for these. The last frame can
    /// also be one that a <see cref="DrawingSurface"/> has drawn. A program that draws into targets of several kinds gives the next one to
    /// <see cref="PrepareAsync(Picture, OutputDescription, in RenderOptions, CancellationToken)"/>.
    /// </para>
    /// <para>
    /// Before the first frame, nothing is known of the target. This method then only prepares the layers and the filters, in linear light, for a target with numbers
    /// from 0 to 1. The other overload also prepares the target.
    /// </para>
    /// <para>
    /// Without this call, or before its task ends, frames are right too: they create what they need, and the first one takes longer. An error in the task stops no
    /// later frame, which tries it again. The call itself only reads the picture, and belongs on the thread that renders. If all is there, its task has ended.
    /// Two rare things are always left to the frame: what the glyphs of a color font need, and an <see cref="RenderOptions.Area"/> with a transparent background.
    /// </para>
    /// <para>
    /// The pipelines stay until <see cref="Dispose"/>, which waits for the one that is being created. A task that has not created the others then ends with an
    /// <see cref="ObjectDisposedException"/>.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="picture"/> is null.</exception>
    /// <exception cref="ObjectDisposedException">The renderer is disposed.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    public Task PrepareAsync(Picture picture, CancellationToken cancellationToken = default)
        => _lastTarget is { } last ? PrepareAsync(picture, last.Output, last.Options, last.Surface, cancellationToken) : PrepareAsync(picture, null, default, surface: null, cancellationToken);

    /// <summary>Creates the pipelines that a picture needs in a target, on another thread, so that the first frame does not wait for them.</summary>
    /// <param name="picture">The picture, as for <see cref="PrepareAsync(Picture, CancellationToken)"/>, whose remarks count here too.</param>
    /// <param name="target">The target of the frame: <see cref="Framebuffer.OutputDescription"/>, or that of a swapchain.</param>
    /// <param name="options">The options of the frame.</param>
    /// <param name="cancellationToken">Stops preparing remaining pipelines. A pipeline already being created finishes first.</param>
    /// <returns>A task that ends when all is there. It has the exception if something cannot be created.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="picture"/> is null.</exception>
    /// <exception cref="ArgumentException">A frame cannot have this target, or not with these options.</exception>
    /// <exception cref="ObjectDisposedException">The renderer is disposed.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    public Task PrepareAsync(Picture picture, OutputDescription target, in RenderOptions options, CancellationToken cancellationToken = default)
        => PrepareAsync(picture, target, options, surface: null, cancellationToken);

    private Task PrepareAsync(Picture picture, OutputDescription? target, in RenderOptions options, SurfaceOptions? surface, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(picture);
        ObjectDisposedException.ThrowIf(_isDisposed, this);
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
