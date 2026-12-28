#version 460
#extension GL_GOOGLE_include_directive : require
#include "Shared.glsl"
#include "SourceOver.glsl"

// The same constant as in Paint.glsl. A plane uses this slot for its primaries instead.
layout(constant_id = 0) const bool HasPaints = true;

layout(set = 0, binding = 0, std430) readonly buffer InstanceBuffer { Instance Instances[]; };
layout(set = 0, binding = 1, std430) readonly buffer DrawBuffer { Draw Draws[]; };
layout(set = 0, binding = 2, std430) readonly buffer ClipBuffer { Clip Clips[]; };
layout(set = 0, binding = 3, std430) readonly buffer ShapeBuffer { Shape Shapes[]; };

layout(push_constant) uniform Constants
{
    vec2 PixelToClip;  // 2 divided by the size of the target
    float DepthScale;  // The distance between the depths of two draws, or 0 if nothing is hidden by its depth
    uint LastInstance; // The first instance of the draw call plus the last one, because opaque ones are drawn from the last to the first
};

layout(location = 0) flat out vec4 OutColor;
layout(location = 1) flat out uvec4 OutTile; // See GetTile
layout(location = 2) flat out ivec2 OutCorner;
layout(location = 3) flat out vec4 OutClip;
layout(location = 4) flat out uint OutClipShape;

void main()
{
    Instance instance = Instances[gl_InstanceIndex];
    uint drawIndex = instance.Draw & 0xFFFFFFu, kind = instance.Draw >> 24;
    Draw draw = Draws[drawIndex];
    Clip clip = Clips[draw.Clip];

    ivec2 vertex = ivec2(gl_VertexIndex & 1, gl_VertexIndex >> 1);
    ivec2 corner = GetCorner(instance, draw);
    vec2 position;
    vec4 rect = clip.Rect;
    if (kind == KindTurnedShape)
    {
        // The sides, and all pixels that they touch. Next to a sharp corner, these are more than the ones of the instance.
        Shape shape = Shapes[instance.First];
        mat2 toShape = mat2(shape.Matrix.xy, shape.Matrix.zw);
        vec2 margin = vec2(length(shape.Matrix.xz), length(shape.Matrix.yw)) * 0.75;
        position = vec2(shape.Origin) + inverse(toShape) * ((shape.HalfSize + margin) * vec2(vertex * 2 - 1) - shape.Offset);
        rect = vec4(max(rect.xy, vec2(corner)), min(rect.zw, vec2(corner + ivec2(instance.Data & 0xFFFFu, instance.Data >> 16))));
    }
    else
    {
        ivec2 first = ivec2(0), size = ivec2(TileSize);
        if (kind == KindSolid || kind == KindShape || kind == KindGlyph)
        {
            size = ivec2(instance.Data & 0xFFFFu, instance.Data >> 16);
        }
        else if (kind == KindAtlas || ((instance.Data >> 24) & FlagBox) != 0)
        {
            first = ivec2(instance.Data & 0xFu, (instance.Data >> 4) & 0xFu);
            size = ivec2((instance.Data >> 8) & 0xFu, (instance.Data >> 12) & 0xFu) + 1 - first;
        }

        // All pixels that the clip touches.
        position = clamp(corner + first + size * vertex, ivec2(floor(clip.Rect.xy)), ivec2(ceil(clip.Rect.zw)));
    }

    OutColor = draw.Color;
    OutTile = GetTile(instance, draw, clip);
    // For a whole rectangle of one color the final alpha is already known here. A negative
    // alpha identifies a paint, including a plane, whose color the fragment shader still needs.
    if (BlendBits != 0 && !HasPaints && OutTile.x == KindWhole && draw.Color.a >= 0)
    {
        OutColor = ForSourceOver(draw.Color);
    }
    OutCorner = corner;
    OutClip = rect;
    OutClipShape = clip.Shape;

    // The number of the draw is its depth: what comes later is larger, and nearer.
    float depth = DepthScale > 0 ? float(drawIndex + 1) * DepthScale : 1;
    gl_Position = vec4(position * PixelToClip - 1, depth, 1);
}
