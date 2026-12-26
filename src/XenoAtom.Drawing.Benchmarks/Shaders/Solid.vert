#version 460
#extension GL_GOOGLE_include_directive : require
#include "../../XenoAtom.Drawing.Vulkan/Shaders/Shared.glsl"

// The same as the one of the renderer, with a constant that makes it one that no driver has seen.
layout(constant_id = 9) const float StudySalt = 1.2345e-30;

// Only what covers whole pixels: opaque paints from the last draw to the first one, or a single large area that is blended.

layout(set = 0, binding = 0, std430) readonly buffer InstanceBuffer { Instance Instances[]; };
layout(set = 0, binding = 1, std430) readonly buffer DrawBuffer { Draw Draws[]; };
layout(set = 0, binding = 2, std430) readonly buffer ClipBuffer { Clip Clips[]; };

layout(push_constant) uniform Constants
{
    vec2 PixelToClip;  // 2 divided by the size of the target
    float DepthScale;  // The distance between the depths of two draws, or 0 if nothing is hidden by its depth
    uint LastInstance; // The first instance of the draw call plus the last one, because opaque ones are drawn from the last to the first
};

layout(location = 0) flat out vec4 OutColor;

void main()
{
    Instance instance = Instances[LastInstance - gl_InstanceIndex];
    uint drawIndex = instance.Draw & 0xFFFFFFu;
    Draw draw = Draws[drawIndex];
    ivec4 solid = Clips[draw.Clip].Solid;

    ivec2 corner = draw.Origin + ivec2(instance.Place & 0xFFFFu, instance.Place >> 16);
    ivec2 size = ivec2(instance.Data & 0xFFFFu, instance.Data >> 16);
    vec2 position = clamp(corner + size * ivec2(gl_VertexIndex & 1, gl_VertexIndex >> 1), solid.xy, max(solid.xy, solid.zw));

    OutColor = draw.Color;
    gl_Position = vec4(position * PixelToClip - 1, DepthScale > 0 ? float(drawIndex + 1) * DepthScale : 1, 1);
    if (StudySalt != 0)
    {
        gl_Position.x += float(gl_VertexIndex) * StudySalt; // With the vertex, because the position ends with a sum of constants
    }
}
