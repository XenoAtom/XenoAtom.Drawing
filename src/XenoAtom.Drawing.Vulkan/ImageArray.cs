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

    // What the fragment shader has besides: the target of the color, the buffers and the atlas.
    private const uint OtherResources = 8;

    private const GraphicsFeatures NeededFeatures = GraphicsFeatures.SampledImageArrayNonUniformIndexing | GraphicsFeatures.RuntimeSizedArrays | GraphicsFeatures.PartiallyBoundArrays;

    private readonly Sampler _sampler;
    private readonly Texture _noTexture;
    private readonly List<BindableResource> _resources = [];

    /// <summary>Creates the layout.</summary>
    /// <param name="device">The device.</param>
    /// <param name="noTexture">What a frame without images has.</param>
    /// <param name="maxTextures">The most textures to use, or 0 for a good number. This is for tests.</param>
    public ImageArray(GraphicsDevice device, Texture noTexture, int maxTextures = 0)
    {
        (_sampler, _noTexture) = (device.LinearSampler, noTexture);
        MaxTextures = 1;
        if ((device.Features & NeededFeatures) == NeededFeatures)
        {
            var limits = device.Adapter.Limits;
            var count = Math.Min(Math.Min(limits.MaxTexturesPerStage, limits.MaxTexturesPerPipeline), limits.MaxResourcesPerStage);
            count = Math.Min(count - Math.Min(count, OtherResources), maxTextures > 0 ? (uint)maxTextures : DefaultMaxTextures);
            MaxTextures = (int)Math.Max(count, 1);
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
