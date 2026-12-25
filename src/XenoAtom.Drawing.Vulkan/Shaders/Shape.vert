#version 460
#extension GL_GOOGLE_include_directive : require
#include "Shared.glsl"

layout(set = 0, binding = 0, std430) readonly buffer InstanceBuffer { Instance Instances[]; };
layout(set = 0, binding = 1, std430) readonly buffer DrawBuffer { Draw Draws[]; };
layout(set = 0, binding = 2, std430) readonly buffer ClipBuffer { Clip Clips[]; };

layout(push_constant) uniform Constants
{
    vec2 PixelToClip; // 2 divided by the size of the target
};

layout(location = 0) flat out vec4 OutColor;
layout(location = 1) flat out uvec4 OutTile; // Kind, data, first edge, and whether the clip cuts pixels
layout(location = 2) flat out ivec2 OutCorner;
layout(location = 3) flat out vec4 OutClip;

void main()
{
    Instance instance = Instances[gl_InstanceIndex];
    Draw draw = Draws[instance.Draw & 0xFFFFFFu];
    Clip clip = Clips[draw.Clip];
    uint kind = instance.Draw >> 24;

    ivec2 corner = draw.Origin + ivec2(instance.Place & 0xFFFFu, instance.Place >> 16);
    ivec2 size = kind == KindSolid ? ivec2(instance.Data & 0xFFFFu, instance.Data >> 16) : ivec2(TileSize);
    ivec2 position = corner + size * ivec2(gl_VertexIndex & 1, gl_VertexIndex >> 1);

    // All pixels that the clip touches.
    position = clamp(position, ivec2(floor(clip.Rect.xy)), ivec2(ceil(clip.Rect.zw)));

    OutColor = draw.Color;
    OutTile = uvec4(kind, instance.Data, instance.First, fract(clip.Rect) == vec4(0) ? 0 : 1);
    OutCorner = corner;
    OutClip = clip.Rect;
    gl_Position = vec4(vec2(position) * PixelToClip - 1, 0, 1);
}
