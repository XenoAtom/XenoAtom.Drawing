#version 460
#extension GL_GOOGLE_include_directive : require
#include "Shared.glsl"

// The pixels of a cell of a seamless layer, for the shader that goes through its lists.

layout(set = 0, binding = 9, std430) readonly buffer CellBuffer { Cell Cells[]; };

layout(push_constant) uniform Constants
{
    vec2 PixelToClip; // 2 divided by the size of the target
    float DepthScale;
    uint LastInstance;
};

layout(location = 0) flat out uvec4 OutLists;

void main()
{
    Cell cell = Cells[gl_InstanceIndex];
    uvec2 corner = uvec2(cell.Place & 0xFFFFu, cell.Place >> 16) + uvec2(gl_VertexIndex & 1, gl_VertexIndex >> 1);
    OutLists = uvec4(cell.First, cell.Count, cell.FirstOfBlock, cell.CountOfBlock);
    gl_Position = vec4(vec2(corner * CellSize) * PixelToClip - 1, 1, 1);
}
