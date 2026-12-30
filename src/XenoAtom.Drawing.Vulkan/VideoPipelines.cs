// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>The pipelines that convert the frames of videos for a <see cref="VideoWriter"/>. Another thread can create them before the first video.</summary>
internal sealed class VideoPipelines : IDisposable
{
    private readonly OwnedObjects _objects = new();
    private readonly bool _hasRollOff;
    private readonly Pipeline[] _pipelines;

    /// <summary>Creates the pipelines.</summary>
    /// <param name="device">The device.</param>
    /// <param name="hasRollOff">Whether to create the lazy highlight roll-off pipelines instead of the standard ones.</param>
    public VideoPipelines(GraphicsDevice device, bool hasRollOff = false)
    {
        _hasRollOff = hasRollOff;
        try
        {
            var (planes, textures) = (CreateLayout(ResourceKind.StructuredBufferReadOnly), CreateLayout(ResourceKind.TextureReadOnly));
            _pipelines = _hasRollOff
                ? [
                    CreatePipeline(CompiledShaders.Shaders.VideoPlanes16RollOff_comp, planes),
                    CreatePipeline(CompiledShaders.Shaders.VideoTextures16RollOff_comp, textures),
                ]
                : [
                    CreatePipeline(CompiledShaders.Shaders.VideoPlanes8_comp, planes), CreatePipeline(CompiledShaders.Shaders.VideoPlanes16_comp, planes),
                    CreatePipeline(CompiledShaders.Shaders.VideoTextures8_comp, textures), CreatePipeline(CompiledShaders.Shaders.VideoTextures16_comp, textures),
                ];
        }
        catch
        {
            _objects.Dispose();
            throw;
        }

        Pipeline CreatePipeline(CompiledShaders.CompressedShader code, ResourceLayout layout)
        {
            var shader = _objects.Add(device.CreateShader(new ShaderDescription(ShaderStages.Compute, code.Decompress())));
            return _objects.Add(device.CreateComputePipeline(new ComputePipelineDescription(shader, layout)));
        }

        ResourceLayout CreateLayout(ResourceKind plane) => _objects.Add(device.CreateResourceLayout(new ResourceLayoutDescription(
            new ResourceLayoutElementDescription("JobBuffer", ResourceKind.StructuredBufferReadOnly, ShaderStages.Compute),
            new ResourceLayoutElementDescription("CurveBuffer", ResourceKind.StructuredBufferReadOnly, ShaderStages.Compute),
            new ResourceLayoutElementDescription("Target", ResourceKind.TextureReadWrite, ShaderStages.Compute),
            new ResourceLayoutElementDescription("PlaneY", plane, ShaderStages.Compute),
            new ResourceLayoutElementDescription("PlaneU", plane, ShaderStages.Compute),
            new ResourceLayoutElementDescription("PlaneV", plane, ShaderStages.Compute),
            new ResourceLayoutElementDescription("PlaneAlpha", plane, ShaderStages.Compute))));
    }

    /// <summary>Gets the one for a frame.</summary>
    /// <param name="hasTextures">Whether its planes are textures, and not in memory.</param>
    /// <param name="isFloat">Whether the result has 16 bits for each number.</param>
    public Pipeline Get(bool hasTextures, bool isFloat)
        => _hasRollOff ? _pipelines[hasTextures ? 1 : 0] : _pipelines[(hasTextures ? 2 : 0) + (isFloat ? 1 : 0)];

    /// <inheritdoc />
    public void Dispose() => _objects.Dispose();
}
