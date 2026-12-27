// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.InteropServices;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>The textures that the shaders with images read: an array, or a single one on a device that cannot choose in an array.</summary>
internal sealed class ImageArray : IDisposable
{
    // Small images share textures, so a frame rarely has more. The descriptors of a larger array would only cost memory.
    private const uint DefaultMaxTextures = 256;

    private const GraphicsFeatures NeededFeatures = GraphicsFeatures.SampledImageArrayNonUniformIndexing | GraphicsFeatures.RuntimeSizedArrays | GraphicsFeatures.PartiallyBoundArrays;

    private readonly Sampler _sampler;
    private readonly Texture _noTexture;
    private readonly List<BindableResource> _resources = [];

    /// <summary>Creates the layout.</summary>
    /// <param name="device">The device.</param>
    /// <param name="noTexture">What a frame without images has.</param>
    /// <param name="others">What the pipelines with the array have besides, for each kind of them.</param>
    /// <param name="maxTextures">The most textures to use, or 0 for a good number. This is for tests.</param>
    public ImageArray(GraphicsDevice device, Texture noTexture, ResourceLayoutElementDescription[][] others, int maxTextures = 0)
    {
        (_sampler, _noTexture) = (device.LinearSampler, noTexture);
        MaxTextures = 1;
        if ((device.Features & NeededFeatures) == NeededFeatures)
        {
            var limits = device.Adapter.Limits;
            var count = GetFreeTextures(others, Math.Min(limits.MaxTexturesPerStage, limits.MaxTexturesPerPipeline), limits.MaxResourcesPerStage);
            MaxTextures = (int)Math.Clamp(count, 1, maxTextures > 0 ? (uint)maxTextures : DefaultMaxTextures);
        }

        // With one texture, the shader does not need to choose.
        Layout = device.CreateResourceLayout(new ResourceLayoutDescription(
            new ResourceLayoutElementDescription("ImageSampler", ResourceKind.Sampler, ShaderStages.Fragment),
            new ResourceLayoutElementDescription("Textures", ResourceKind.TextureReadOnly, ShaderStages.Fragment) { Count = (uint)MaxTextures }));
    }

    /// <summary>Gets how many textures a draw call can have.</summary>
    public int MaxTextures { get; }

    /// <summary>Gets whether the shaders have an array.</summary>
    public bool IsArray => MaxTextures > 1;

    /// <summary>Gets the layout of the resources.</summary>
    public ResourceLayout Layout { get; }

    /// <summary>Gets how many textures a device allows besides the other resources of a pipeline.</summary>
    /// <param name="others">The other resources, for each kind of pipeline.</param>
    /// <param name="maxTextures">How many textures a pipeline can have.</param>
    /// <param name="maxResources">How many resources a fragment shader can have. Samplers do not count, but the target of its color does.</param>
    internal static uint GetFreeTextures(ResourceLayoutElementDescription[][] others, uint maxTextures, uint maxResources)
    {
        var result = uint.MaxValue;
        foreach (var elements in others)
        {
            var (textures, resources) = (0u, 1u);
            foreach (var element in elements)
            {
                if (element.Kind == ResourceKind.TextureReadOnly)
                {
                    textures += element.Count;
                }
                if (element.Kind != ResourceKind.Sampler && (element.Stages & ShaderStages.Fragment) != 0)
                {
                    resources += element.Count;
                }
            }
            result = Math.Min(result, Math.Min(maxTextures - Math.Min(maxTextures, textures), maxResources - Math.Min(maxResources, resources)));
        }
        return result;
    }

    /// <summary>Sets the textures of a batch.</summary>
    /// <param name="commands">The commands, which have a pipeline with the layout.</param>
    /// <param name="slot">The place of the layout in the pipeline.</param>
    /// <param name="images">The images of the frame.</param>
    /// <param name="batch">The batch.</param>
    public void Set(CommandBuffer commands, uint slot, ImageBatches images, in ImageBatch batch)
    {
        try
        {
            _resources.Add(_sampler);
            foreach (var page in CollectionsMarshal.AsSpan(images.Pages).Slice(batch.FirstPage, batch.PageCount))
            {
                _resources.Add(page.Resource);
                if (page is ImagePage image)
                {
                    image.SurfaceReaders?.Add(commands.CurrentRecording);
                    if (image.CanReset)
                    {
                        image.Texture!.Readers.Add(commands.CurrentRecording);
                    }
                }
            }
            if (batch.PageCount == 0)
            {
                _resources.Add(_noTexture);
            }
            commands.SetGraphicsResources(slot, CollectionsMarshal.AsSpan(_resources));
        }
        finally
        {
            _resources.Clear(); // A failed binding must not leave textures for the next frame.
        }
    }

    /// <inheritdoc />
    public void Dispose() => Layout.Dispose();
}
