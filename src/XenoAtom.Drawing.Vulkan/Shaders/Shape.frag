#version 460
#extension GL_GOOGLE_include_directive : require
#include "Shared.glsl"

layout(set = 0, binding = 3, std430) readonly buffer ShapeBuffer { Shape Shapes[]; };
layout(set = 0, binding = 4, std430) readonly buffer EdgeBuffer { uvec2 Edges[]; };

layout(location = 0) flat in vec4 InColor;
layout(location = 1) flat in uvec4 InTile;
layout(location = 2) flat in ivec2 InCorner;
layout(location = 3) flat in vec4 InClip;
layout(location = 4) flat in uint InClipShape;

layout(location = 0) out vec4 OutColor;

// The part of a pixel that is inside of the rectangle of the clip. Everything below takes it for a whole pixel: it moves and scales the
// positions, and that changes no share of an area.
struct Box
{
    vec2 Corner; // In pixels of the target
    vec2 Size;
    vec2 Scale;  // 1 divided by the size
};

// Of 16 samples, each has a row and a column of its own.
const vec4 SampleRows[4] = vec4[](vec4(0.5, 1.5, 2.5, 3.5) / 16, vec4(4.5, 5.5, 6.5, 7.5) / 16, vec4(8.5, 9.5, 10.5, 11.5) / 16, vec4(12.5, 13.5, 14.5, 15.5) / 16);
const vec4 SampleColumns[4] = vec4[](vec4(13.5, 4.5, 9.5, 0.5) / 16, vec4(5.5, 14.5, 10.5, 3.5) / 16, vec4(7.5, 12.5, 1.5, 6.5) / 16, vec4(15.5, 11.5, 2.5, 8.5) / 16);

vec4 ToBox(uvec2 edge, Box box)
{
    vec4 points = vec4(edge.x & 0xFFFFu, edge.x >> 16, edge.y & 0xFFFFu, edge.y >> 16) * (1.0 / 2048);
    return (points - box.Corner.xyxy) * box.Scale.xyxy;
}

// The area at the right of an edge, with the sign of its direction, and whether the edge goes through the inside of the pixel.
float GetArea(vec4 edge, out bool isInside)
{
    float start = clamp(edge.y, 0, 1), end = clamp(edge.w, 0, 1);
    if (start == end)
    {
        isInside = start > 0 && start < 1 && min(edge.x, edge.z) < 1 && max(edge.x, edge.z) > 0; // Horizontal
        return 0;
    }

    // How much is at the right of the line, between the heights where it enters and leaves the pixel.
    float slope = (edge.z - edge.x) / (edge.w - edge.y);
    float startX = start == edge.y ? edge.x : edge.x + (start - edge.y) * slope;
    float endX = end == edge.w ? edge.z : edge.x + (end - edge.y) * slope;
    float left = min(startX, endX), right = max(startX, endX), width = right - left;
    isInside = left < 1 && right > 0;
    float first = clamp(left, 0, 1), last = clamp(right, 0, 1);
    float share = width < 1e-4
        ? clamp(1 - 0.5 * (left + right), 0, 1)
        : (min(right, 0) - min(left, 0) + (last - first) * (1 - 0.5 * (first + last))) / width;
    return (end - start) * share;
}

float GetInside(float winding, bool isEvenOdd)
{
    winding = abs(winding);
    return isEvenOdd ? abs(winding - 2 * round(winding * 0.5)) : min(winding, 1);
}

// The winding numbers at the 16 samples.
void GetWindings(int winding, uint first, uint count, Box box, out ivec4 windings[4])
{
    windings = ivec4[](ivec4(winding), ivec4(winding), ivec4(winding), ivec4(winding));
    for (uint i = 0; i < count; i++)
    {
        vec4 edge = ToBox(Edges[first + i], box);
        if (max(edge.y, edge.w) <= 0 || min(edge.y, edge.w) >= 1 || edge.y == edge.w)
        {
            continue;
        }
        float slope = (edge.z - edge.x) / (edge.w - edge.y);
        for (int j = 0; j < 4; j++)
        {
            vec4 rows = SampleRows[j];
            bvec4 isAcross = notEqual(lessThanEqual(vec4(edge.y), rows), lessThanEqual(vec4(edge.w), rows));
            bvec4 isRight = lessThanEqual(edge.x + (rows - edge.y) * slope, SampleColumns[j]);
            windings[j] += ivec4(isAcross) * ivec4(isRight) * (edge.y < edge.w ? 1 : -1);
        }
    }
}

// A bit for each sample.
uint ToMask(bvec4 a, bvec4 b, bvec4 c, bvec4 d)
{
    const uvec4 bits = uvec4(1, 2, 4, 8);
    return uint(dot(vec4(a), vec4(bits))) | (uint(dot(vec4(b), vec4(bits))) << 4) | (uint(dot(vec4(c), vec4(bits))) << 8) | (uint(dot(vec4(d), vec4(bits))) << 12);
}

uint GetMask(ivec4 windings[4], bool isEvenOdd)
{
    ivec4 mask = ivec4(isEvenOdd ? 1 : -1), zero = ivec4(0);
    return ToMask(notEqual(windings[0] & mask, zero), notEqual(windings[1] & mask, zero), notEqual(windings[2] & mask, zero), notEqual(windings[3] & mask, zero));
}

// If the samples find more than two winding numbers, contours overlap in the pixel. Then the share of the samples that are inside is the result.
float GetInsideOfSamples(float area, int winding, uint first, uint count, bool isEvenOdd, Box box)
{
    ivec4 windings[4];
    GetWindings(winding, first, count, box, windings);
    ivec4 low = min(min(windings[0], windings[1]), min(windings[2], windings[3]));
    ivec4 high = max(max(windings[0], windings[1]), max(windings[2], windings[3]));
    return max(max(high.x, high.y), max(high.z, high.w)) - min(min(low.x, low.y), min(low.z, low.w)) <= 1
        ? GetInside(area, isEvenOdd)
        : float(bitCount(GetMask(windings, isEvenOdd))) / 16;
}

int GetWinding()
{
    return ((InTile.y >> 24) & FlagBox) != 0 ? 0 : int(InTile.y << 16) >> 16;
}

float GetCoverageOfEdges(Box box)
{
    int winding = GetWinding();
    uint count = (InTile.y >> 16) & 0xFFu, flags = InTile.y >> 24, first = InTile.z;
    bool isEvenOdd = (flags & FlagEvenOdd) != 0;

    // One edge divides the pixel into two parts, and so do two that meet, here or elsewhere. Only others can overlap.
    float area = winding;
    int inside = 0;
    uint last = 0;
    bool mayOverlap = false;
    for (uint i = 0; i < count; i++)
    {
        uvec2 edge = Edges[first + i];
        vec2 heights = vec2(edge >> 16) * (1.0 / 2048);
        if (min(heights.x, heights.y) >= box.Corner.y + box.Size.y || max(heights.x, heights.y) <= box.Corner.y)
        {
            continue; // Most edges: this saves up to a tenth of the time
        }
        bool isInside;
        area += GetArea(ToBox(edge, box), isInside);
        if (isInside)
        {
            mayOverlap = inside > 1 || (inside == 1 && edge.x != last);
            last = edge.y;
            inside++;
        }
    }
    return mayOverlap && (flags & FlagMayOverlap) != 0 ? GetInsideOfSamples(area, winding, first, count, isEvenOdd, box) : GetInside(area, isEvenOdd);
}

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

// Whether something covers a pixel neither completely nor not at all, up to rounding errors.
bool IsPart(float coverage)
{
    return abs(coverage - 0.5) < 0.499;
}

float GetCorner(vec4 radii, vec2 position)
{
    vec2 pair = position.y < 0 ? radii.xy : radii.wz;
    return position.x < 0 ? pair.x : pair.y;
}

// How much of the pixel around a position is in a rounded rectangle. The columns of the matrix say how the position changes from a pixel to
// the next one.
float GetRoundedRect(vec2 position, mat2 matrix, vec2 halfSize, vec2 radius)
{
    vec2 gradientX = vec2(matrix[0].x, matrix[1].x), gradientY = vec2(matrix[0].y, matrix[1].y);
    float width = GetHalfPlane(position.x - halfSize.x, gradientX) - GetHalfPlane(position.x + halfSize.x, gradientX);
    float height = GetHalfPlane(position.y - halfSize.y, gradientY) - GetHalfPlane(position.y + halfSize.y, gradientY);
    float coverage = max(width, 0) * max(height, 0);

    vec2 fromCenter = abs(position) - (halfSize - radius);
    if (min(radius.x, radius.y) > 0 && min(fromCenter.x, fromCenter.y) > 0)
    {
        // In a corner, where the ellipse is a circle with the radius 1. The line that touches it is moved by the mean distance to it in the
        // pixel, which depends on how much it is bent.
        vec2 unit = fromCenter / radius;
        float distance = length(unit);
        vec2 normal = unit / (radius * distance) * sign(position);
        vec2 gradient = normal.x * gradientX + normal.y * gradientY;
        float scale = determinant(matrix) / (radius.x * radius.y);
        coverage = min(coverage, GetHalfPlane(distance - 1 + scale * scale / (24 * dot(gradient, gradient)), gradient));
    }
    return coverage;
}

float GetCoverageOfShape(Shape shape, Box box)
{
    mat2 matrix = mat2(shape.Matrix.xy, shape.Matrix.zw);
    vec2 position = matrix * (box.Corner - vec2(shape.Origin) + box.Size * 0.5) + shape.Offset;
    matrix = mat2(matrix[0] * box.Size.x, matrix[1] * box.Size.y);
    vec2 radius = vec2(GetCorner(shape.RadiusX, position), GetCorner(shape.RadiusY, position));
    float coverage = GetRoundedRect(position, matrix, shape.HalfSize, radius);
    if (min(shape.InnerHalfSize.x, shape.InnerHalfSize.y) > 0)
    {
        coverage -= GetRoundedRect(position, matrix, shape.InnerHalfSize, max(radius - shape.Inset, 0));
    }
    return clamp(coverage, 0, 1);
}

bvec4 IsInRoundedRect(vec4 x, vec4 y, vec2 halfSize, vec2 radius)
{
    x = abs(x);
    y = abs(y);
    vec4 cornerX = max(x - (halfSize.x - radius.x), 0) / max(radius.x, 1e-30), cornerY = max(y - (halfSize.y - radius.y), 0) / max(radius.y, 1e-30);
    bvec4 isInCorner = lessThanEqual(cornerX * cornerX + cornerY * cornerY, vec4(1));
    bvec4 isInRect = lessThanEqual(max(x - halfSize.x, y - halfSize.y), vec4(0));
    bvec4 isNoCorner = lessThanEqual(min(cornerX, cornerY), vec4(0));
    return bvec4(uvec4(isInRect) & (uvec4(isInCorner) | uvec4(isNoCorner)));
}

uint GetMaskOfShape(Shape shape, Box box)
{
    mat2 matrix = mat2(shape.Matrix.xy, shape.Matrix.zw);
    vec2 center = matrix * (box.Corner - vec2(shape.Origin) + box.Size * 0.5) + shape.Offset;
    vec2 radius = vec2(GetCorner(shape.RadiusX, center), GetCorner(shape.RadiusY, center));
    bool hasInner = min(shape.InnerHalfSize.x, shape.InnerHalfSize.y) > 0;
    bvec4 isInside[4];
    for (int i = 0; i < 4; i++)
    {
        vec4 columns = (SampleColumns[i] - 0.5) * box.Size.x, rows = (SampleRows[i] - 0.5) * box.Size.y;
        vec4 x = center.x + matrix[0].x * columns + matrix[1].x * rows, y = center.y + matrix[0].y * columns + matrix[1].y * rows;
        isInside[i] = IsInRoundedRect(x, y, shape.HalfSize, radius);
        if (hasInner)
        {
            isInside[i] = bvec4(uvec4(isInside[i]) & (1u - uvec4(IsInRoundedRect(x, y, shape.InnerHalfSize, max(radius - shape.Inset, 0)))));
        }
    }
    return ToMask(isInside[0], isInside[1], isInside[2], isInside[3]);
}

void main()
{
    vec2 pixel = floor(gl_FragCoord.xy);
    Box box = Box(pixel, vec2(1), vec2(1));
    float share = 1;
    if (InTile.w != 0)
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
    float coverage = 1;
    if (kind == KindEdges)
    {
        coverage = GetCoverageOfEdges(tileBox);
    }
    else if (kind >= KindShape)
    {
        coverage = GetCoverageOfShape(Shapes[InTile.z], box);
    }
    else if (kind == KindCoverage)
    {
        uvec2 local = uvec2(pixel) - InCorner;
        uvec2 bytes = Edges[InTile.z + local.y * 2 + (local.x >> 3)];
        uint x = local.x & 7u;
        coverage = float(((x < 4 ? bytes.x : bytes.y) >> ((x & 3u) * 8)) & 0xFFu) / 255;
    }

    // The clips that are formulas. Where one cuts a pixel that is only partly covered, the samples say what is left of both.
    uint mask = 0xFFFFu;
    bool hasMask = false;
    for (uint i = InClipShape; i != None; i = Shapes[i].Next)
    {
        float visible = GetCoverageOfShape(Shapes[i], box);
        if (IsPart(visible) && IsPart(coverage) && kind != KindCoverage)
        {
            if (!hasMask)
            {
                hasMask = true;
                if (kind == KindEdges)
                {
                    ivec4 windings[4];
                    GetWindings(GetWinding(), InTile.z, (InTile.y >> 16) & 0xFFu, tileBox, windings);
                    mask = GetMask(windings, ((InTile.y >> 24) & FlagEvenOdd) != 0);
                }
                else if (kind >= KindShape)
                {
                    mask = GetMaskOfShape(Shapes[InTile.z], box);
                }
            }
            mask &= GetMaskOfShape(Shapes[i], box);
            coverage = min(coverage, float(bitCount(mask)) / 16);
        }
        else
        {
            coverage *= visible;
        }
    }
    OutColor = InColor * (coverage * share);
}
