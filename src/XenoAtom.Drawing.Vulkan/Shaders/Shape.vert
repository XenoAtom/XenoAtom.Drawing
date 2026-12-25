#version 460
#extension GL_GOOGLE_include_directive : require
#include "Shared.glsl"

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

// Whether a pixel of the target has several samples. The sides of a turned shape must be beyond all samples of the pixels that it touches.
layout(constant_id = 2) const bool HasSamples = false;

layout(location = 0) flat out vec4 OutColor;
layout(location = 1) flat out uvec4 OutTile; // The kind, the data, the first edge, the shape or the place in the atlas, and whether the clip cuts pixels (1 bit) with the weight of the draw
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
    ivec2 corner = draw.Origin + ivec2(instance.Place & 0xFFFFu, instance.Place >> 16);
    uint index = instance.First;
    vec2 position;
    if (kind == KindTurnedShape)
    {
        // The sides, and all pixels that they touch.
        Shape shape = Shapes[instance.First];
        mat2 toShape = mat2(shape.Matrix.xy, shape.Matrix.zw);
        vec2 margin = vec2(length(shape.Matrix.xz), length(shape.Matrix.yw)) * (HasSamples ? 1.5 : 0.75);
        position = vec2(shape.Origin) + inverse(toShape) * ((shape.HalfSize + margin) * vec2(vertex * 2 - 1) - shape.Offset);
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

    if (kind == KindAtlas)
    {
        uint slot = instance.Data >> 16;
        index = (slot % AtlasColumns * TileSize) | ((slot / AtlasColumns * TileSize) << 16);
    }
    else if (kind == KindGlyph)
    {
        kind = KindAtlas; // For a pixel, there is no difference
    }

    bool isCut = fract(clip.Rect) != vec4(0) || kind == KindTurnedShape;
    if (kind == KindSolid && !isCut && clip.Shape == None)
    {
        kind = KindWhole;
    }

    OutColor = draw.Color;
    OutTile = uvec4(kind, instance.Data, index, (isCut ? 1 : 0) | (draw.Weight << 1));
    OutCorner = corner;
    OutClip = clip.Rect;
    OutClipShape = clip.Shape;

    // The number of the draw is its depth: what comes later is larger, and nearer.
    float depth = DepthScale > 0 ? float(drawIndex + 1) * DepthScale : 1;
    gl_Position = vec4(position * PixelToClip - 1, depth, 1);
}
