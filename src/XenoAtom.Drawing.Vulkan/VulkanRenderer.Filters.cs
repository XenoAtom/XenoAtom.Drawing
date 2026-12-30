// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan;

// The pipelines for the steps of a filter.
public sealed partial class VulkanRenderer
{
    // One for each way from BlendWay.Filter on. All steps draw into the same kind of page, so this is all there is.
    private const int CountOfFilterPipelines = BlendWay.FilterNeighbors - BlendWay.Filter + 1;

    private readonly PipelineSet<Pipeline> _filterPipelines;

    private Pipeline CreateFilterPipeline(int index)
    {
        return (BlendWay.Filter + index) switch
        {
            BlendWay.Filter => CreateBlendPipeline(LayerTargets.OutputWithoutDepth, null, _filterShaders, [_layout, _imageArray.Layout], 0),
            BlendWay.FilterProgram => CreateBlendPipeline(LayerTargets.OutputWithoutDepth, null, _filterProgramShaders, [_layout, _imageArray.Layout, _convertLayout], 0),
            _ => CreateBlendPipeline(LayerTargets.OutputWithoutDepth, null, _filterNeighborsShaders, [_layout, _imageArray.Layout, _convertLayout], 0),
        };
    }
}
