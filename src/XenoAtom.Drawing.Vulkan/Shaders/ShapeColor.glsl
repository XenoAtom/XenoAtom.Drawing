// The color of a pixel of a shape. Shape.frag and the ones with images, with subpixels or for seamless layers include it.
#include "Rounding.glsl"
#include "Shared.glsl"
#include "SourceOver.glsl"

layout(set = 0, binding = 3, std430) readonly buffer ShapeBuffer { Shape Shapes[]; };
layout(set = 0, binding = 4, std430) readonly buffer EdgeBuffer { uvec2 Edges[]; };
layout(set = 0, binding = 5) uniform texture2D Atlas;

#ifdef IS_SEAMLESS
layout(location = 0) flat in uvec4 InLists; // The first entry and the number of entries for the cell, and for its block

// For the instance at which the pixel looks.
vec4 InColor;
uvec4 InTile;
ivec2 InCorner;
vec4 InClip;
uint InClipShape;
const bool HasClipShapes = true;
#else
layout(location = 0) flat in vec4 InColor;
layout(location = 1) flat in uvec4 InTile;
layout(location = 2) flat in ivec2 InCorner;
layout(location = 3) flat in vec4 InClip;
layout(location = 4) flat in uint InClipShape;

// Whether a shape of the draw call can have a clip that is not a rectangle. The others have a pipeline without the code for it, which needs so many registers
// that each pixel takes longer, also one without a clip.
layout(constant_id = 7) const bool HasClipShapes = true;
#endif

#ifdef HAS_SUBPIXELS
layout(location = 0, index = 0) out vec4 OutColor;
layout(location = 0, index = 1) out vec4 OutCoverage; // How much of the target each color of the pixel hides
#elif defined(HAS_SECOND_COLOR)
layout(location = 0, index = 0) out vec4 OutColor;
layout(location = 0, index = 1) out vec4 OutRest; // How much of the target stays
#else
layout(location = 0) out vec4 OutColor;
#endif

#include "TileCoverage.glsl"

float ReadAtlas(ivec2 place)
{
    return RoundCoverage(texelFetch(Atlas, place, 0).r);
}

#ifdef IS_PLANE
#include "Plane.glsl"
#else
#include "Paint.glsl"
#include "TextWeight.glsl"
#endif

// The share of a pixel where a linear function is negative. It has this value in the middle and this gradient.
float GetHalfPlane(float value, vec2 gradient)
{
    gradient = abs(gradient);
    float large = max(gradient.x, gradient.y), small = min(gradient.x, gradient.y), distance = abs(value);
    if (distance <= (large - small) * 0.5)
    {
        return 0.5 - value / large; // The line leaves the pixel at two opposite sides
    }
    float rest = max((large + small) * 0.5 - distance, 0); // It cuts a corner, or nothing
    float share = rest * rest / max(2 * large * small, 1e-30);
    return value > 0 ? share : 1 - share;
}

// The same if the line is parallel to a side of the pixel. Then only one number of the gradient is not 0.
float GetHalfPlane(float value, float gradient)
{
    return clamp(0.5 - value / abs(gradient), 0, 1);
}

// Whether something covers a pixel neither completely nor not at all, up to rounding errors.
bool IsPart(float coverage)
{
    return abs(coverage - 0.5) < 0.499;
}

// On which side of the point where the corners meet a position is: -1 or 1 for each axis.
vec2 GetSide(Shape shape, vec2 position)
{
    return mix(vec2(-1), vec2(1), greaterThanEqual(position, shape.Split));
}

vec2 GetRadius(Shape shape, vec2 side)
{
    vec2 x = side.y < 0 ? shape.RadiusX.xy : shape.RadiusX.wz, y = side.y < 0 ? shape.RadiusY.xy : shape.RadiusY.wz;
    return side.x < 0 ? vec2(x.x, y.x) : vec2(x.y, y.y);
}

// How much of the pixel around a position is in a rounded rectangle. The columns of the matrix say how the position changes from a pixel to
// the next one.
float GetRoundedRect(vec2 position, mat2 matrix, bool isTurned, vec2 halfSize, vec2 radius, vec2 side)
{
    vec2 gradientX = vec2(matrix[0].x, matrix[1].x), gradientY = vec2(matrix[0].y, matrix[1].y);
    float width, height;
    if (isTurned)
    {
        width = GetHalfPlane(position.x - halfSize.x, gradientX) - GetHalfPlane(position.x + halfSize.x, gradientX);
        height = GetHalfPlane(position.y - halfSize.y, gradientY) - GetHalfPlane(position.y + halfSize.y, gradientY);
    }
    else
    {
        width = GetHalfPlane(position.x - halfSize.x, gradientX.x) - GetHalfPlane(position.x + halfSize.x, gradientX.x);
        height = GetHalfPlane(position.y - halfSize.y, gradientY.y) - GetHalfPlane(position.y + halfSize.y, gradientY.y);
    }
    float coverage = max(width, 0) * max(height, 0);

    vec2 fromCenter = position * side - (halfSize - radius);
    if (min(radius.x, radius.y) > 0 && min(fromCenter.x, fromCenter.y) > 0)
    {
        // In a corner, where the ellipse is a circle with the radius 1. The line that touches it is moved by the mean distance to it in the
        // pixel, which depends on how much it is bent.
        vec2 unit = fromCenter / radius;
        float distance = length(unit);
        vec2 normal = unit / (radius * distance) * side;
        vec2 gradient = normal.x * gradientX + normal.y * gradientY;
        float scale = determinant(matrix) / (radius.x * radius.y);
        coverage = min(coverage, GetHalfPlane(distance - 1 + scale * scale / (24 * dot(gradient, gradient)), gradient));
    }
    return coverage;
}

float GetCoverageOfShape(Shape shape, Box box)
{
    mat2 matrix = mat2(shape.Matrix.xy, shape.Matrix.zw);
    precise vec2 position = matrix * (box.Corner - vec2(shape.Origin) + box.Size * 0.5) + shape.Offset;
    matrix = mat2(matrix[0] * box.Size.x, matrix[1] * box.Size.y);
    vec2 side = GetSide(shape, position), radius = GetRadius(shape, side), inner = shape.HalfSize - shape.Inset;
    bool isTurned = shape.Matrix.y != 0 || shape.Matrix.z != 0;
    float coverage = GetRoundedRect(position, matrix, isTurned, shape.HalfSize, radius, side);
    if (min(inner.x, inner.y) > 0)
    {
        coverage -= GetRoundedRect(position, matrix, isTurned, inner, max(radius - shape.Inset, 0), side);
    }
    return clamp(coverage, 0, 1);
}

bvec4 IsInRoundedRect(vec4 x, vec4 y, vec2 halfSize, vec2 radius)
{
    precise vec4 dx = max(x - (halfSize.x - radius.x), 0);
    precise vec4 dy = max(y - (halfSize.y - radius.y), 0);
    vec2 divisor = max(radius, 1e-30);
    precise vec2 scale = vec2(1) / divisor;
    precise vec4 cornerX = dx * scale.x, cornerY = dy * scale.y;
    precise vec4 squared = cornerX * cornerX + cornerY * cornerY;

    // A division can itself multiply by a rounded reciprocal, putting (5, 12) outside
    // a circle of radius 13. Correct the quotients with their remainders near the edge.
    // Allow 2.5 ulps per division and half an ulp per product and sum in the edge check.
    bvec4 nearEdge = lessThanEqual(abs(squared - 1), vec4(16.0 / 8388608));
    if (any(nearEdge))
    {
        precise vec4 rx = fma(-cornerX, vec4(divisor.x), dx);
        precise vec4 ry = fma(-cornerY, vec4(divisor.y), dy);
        precise vec4 ux = fma(rx, vec4(scale.x), cornerX);
        precise vec4 uy = fma(ry, vec4(scale.y), cornerY);
        squared = mix(squared, ux * ux + uy * uy, nearEdge);
    }
    bvec4 isInCorner = lessThanEqual(squared, vec4(1));
    bvec4 isInRect = lessThanEqual(max(x - halfSize.x, y - halfSize.y), vec4(0));
    bvec4 isNoCorner = lessThanEqual(min(cornerX, cornerY), vec4(0));
    return bvec4(uvec4(isInRect) & (uvec4(isInCorner) | uvec4(isNoCorner)));
}

uint GetMaskOfShape(Shape shape, Box box)
{
    mat2 matrix = mat2(shape.Matrix.xy, shape.Matrix.zw);
    precise vec2 center = matrix * (box.Corner - vec2(shape.Origin) + box.Size * 0.5) + shape.Offset;
    vec2 radius = GetRadius(shape, GetSide(shape, center)), inner = shape.HalfSize - shape.Inset;
    bool hasInner = min(inner.x, inner.y) > 0;
    // The low 16 bits are the samples within the outer edge. The high 16 are the hole.
    // Use the same loop for both so the shader needs only one copy of the corner test.
    vec2 innerRadius = max(radius - shape.Inset, 0);
    uint mask = 0;
    for (int j = 0; j < (hasInner ? 8 : 4); j++)
    {
        int i = j & 3;
        vec4 columns = (SampleColumns[i] - 0.5) * box.Size.x, rows = (SampleRows[i] - 0.5) * box.Size.y;
        precise vec4 x = center.x + matrix[0].x * columns + matrix[1].x * rows, y = center.y + matrix[0].y * columns + matrix[1].y * rows;
        x = mix(-x, x, greaterThanEqual(x, vec4(shape.Split.x)));
        y = mix(-y, y, greaterThanEqual(y, vec4(shape.Split.y)));
        bvec4 inside = IsInRoundedRect(x, y, j < 4 ? shape.HalfSize : inner, j < 4 ? radius : innerRadius);
        mask |= uint(dot(vec4(inside), vec4(1, 2, 4, 8))) << (4 * j);
    }
    return mask & ~(mask >> 16) & 0xFFFFu;
}

#include "ClipCoverage.glsl"

#ifdef HAS_BLEND_MODES
#include "Blend.glsl"
#endif

#ifdef IS_SEAMLESS
#include "SeamlessShapes.glsl"
#else
// The share of the pixel that the shape and its clips leave. For text with subpixels, each color has another factor.
float GetCoverage(vec4 color, inout vec3 coverageOfColors)
{
    vec2 pixel = floor(gl_FragCoord.xy);
    Box box = Box(pixel, vec2(1), vec2(1));
    float share = 1;
    if ((InTile.w & 1u) != 0)
    {
        vec2 end = clamp(InClip.zw, pixel, pixel + 1);
        box.Corner = clamp(InClip.xy, pixel, pixel + 1);
        box.Size = end - box.Corner;
        share = box.Size.x * box.Size.y;
        if (share <= 0 || min(box.Size.x, box.Size.y) <= 0)
        {
            discard;
        }
        box.Scale = 1 / box.Size;
    }

    uint kind = InTile.x;
    Box tileBox = Box(box.Corner - vec2(InCorner), box.Size, box.Scale);
    float coverage = 1, coverageOfByte = 1;
    if (kind == KindEdges)
    {
        // As in the atlas, or a tile would change as soon as its coverage is kept.
        coverage = RoundCoverage(GetCoverageOfEdges(InTile.y, InTile.z, tileBox));
    }
    else if (kind >= KindShape)
    {
        coverage = GetCoverageOfShape(Shapes[InTile.z], box);
    }
    else if (kind == KindAtlas)
    {
        coverageOfByte = ReadAtlas(ivec2(InTile.z & 0xFFFFu, InTile.z >> 16) + ivec2(pixel) - InCorner);
    }
    else if (kind == KindCoverage)
    {
        coverageOfByte = GetCoverageOfBytes(InTile.z, uvec2(pixel) - InCorner);
    }

#ifndef IS_PLANE
    float weight = ((InTile.w >> 1) & 0xFFu) / 255.0;
    if (weight > 0)
    {
        // Before the clips: where one cuts a glyph is no edge of the glyph. Two calls would make all other shapes slower too.
        float light = clamp(dot(color.rgb, vec3(0.2126, 0.7152, 0.0722)) / max(color.a, MinAlpha), 0, 1);
        float weighted = GetWeightedCoverage(min(coverage, coverageOfByte), light, weight);
        if (kind == KindEdges)
        {
            coverage = weighted;
        }
        else
        {
            coverageOfByte = weighted;
        }
    }
#ifdef HAS_SUBPIXELS
    if (((InTile.w >> 1) & FlagSubpixels) != 0)
    {
        // Each color has an image and a weight of its own.
        ivec2 place = ivec2(InTile.z & 0xFFFFu, InTile.z >> 16) + ivec2(pixel) - InCorner;
        vec3 light = clamp(color.rgb / max(color.a, MinAlpha), 0, 1);
        for (int i = 0; i < 3; i++)
        {
            coverageOfColors[i] = GetWeightedCoverage(ReadAtlas(place + ivec2(i * int(InTile.y & 0xFFFFu), 0)), light[i], weight);
        }
        coverageOfByte = 1;
    }
#endif
#endif

    // A byte has no mask. Multiply it by the intersection of the clips, not by each clip separately.
    share *= coverageOfByte;

    // Where a clip cuts a pixel that is only partly covered, the samples say what is left of both.
    uint mask = 0xFFFFu;
    bool hasMask = false;
    uint firstClip = None;
    for (uint i = HasClipShapes ? InClipShape : None; i != None; i = Shapes[i].Next)
    {
        float visible = GetCoverageOfClip(i, ivec2(pixel), box, share);
        if (IsPart(visible) && IsPart(coverage))
        {
            // A formula has no tile grid. GetMaskOfClip can read it just like a clip,
            // so the two partial outlines share one copy of the mask calculation.
            uint first = None;
            if (!hasMask)
            {
                hasMask = true;
                first = firstClip;
                if (first == None)
                {
                    if (kind >= KindShape)
                    {
                        first = InTile.z;
                    }
                    else if (kind == KindEdges)
                    {
                        mask = GetMaskOfEdges(InTile.y, InTile.z, tileBox);
                    }
                }
            }
            uint clipMask;
            for (int pass = first == None ? 1 : 0; pass < 2; pass++)
            {
                uint samples = GetMaskOfClip(pass == 0 ? first : i, ivec2(pixel), box);
                if (pass == 0)
                {
                    mask = samples;
                }
                else
                {
                    clipMask = samples;
                }
            }
            coverage = HasTiles(Shapes[i]) && (Shapes[i].Tiles & 1u) != 0
                ? coverage - GetIntersection(coverage, 1 - visible, mask, ~clipMask & 0xFFFFu)
                : GetIntersection(coverage, visible, mask, clipMask);
            mask &= clipMask;
        }
        else
        {
            // If the shape covers the pixel, the first partial edge belongs to a clip.
            if (IsPart(visible) && coverage >= 0.999)
            {
                firstClip = i;
            }
            coverage *= visible;
        }
    }
    return coverage * share;
}

void main()
{
    // Most pixels of a large shape are completely inside, and the code for its edges costs more than the color of a pixel.
#ifndef IS_PLANE
    if (BlendBits != 0 && !HasPaints && InTile.x == KindWhole)
    {
        OutColor = InColor; // Shape.vert already applied ForSourceOver
#ifdef HAS_SUBPIXELS
        OutCoverage = vec4(InColor.a);
#endif
        return;
    }
#endif
    vec4 color = GetColor(InColor);
    float coverage = 1;
    vec3 coverageOfColors = vec3(1);
    if (InTile.x != KindWhole)
    {
        coverage = GetCoverage(color, coverageOfColors);
    }
#ifdef HAS_SUBPIXELS
    coverageOfColors *= coverage;
    float largest = max(coverageOfColors.r, max(coverageOfColors.g, coverageOfColors.b));
    OutCoverage = color.a * vec4(coverageOfColors, largest);
    OutColor = ForSourceOver(color.rgb * coverageOfColors, OutCoverage);
#elif defined(HAS_SECOND_COLOR)
    OutColor = color * coverage;
    OutRest = GetRest(color, coverage);
#elif defined(HAS_BLEND_MODES)
    OutColor = Blend(color, coverage);
#else
    OutColor = ForSourceOver(color * coverage);
#endif
}
#endif
